package dev.ordex

import android.net.Uri
import android.provider.OpenableColumns
import androidx.compose.runtime.*
import kotlinx.coroutines.*
import okhttp3.Call
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONArray
import java.io.*
import java.util.UUID
import java.security.MessageDigest

data class Node(val path:String,val name:String,val dir:Boolean,val size:Long,val time:Long)
class Transfers(val state:Controller,val scope:CoroutineScope){
    val app=state.app
    var folder by mutableStateOf("")
    var entries by mutableStateOf(listOf<Node>())
    var progress by mutableFloatStateOf(-1f)
    var title by mutableStateOf("")
    var retry by mutableStateOf<(() -> Unit)?>(null)
    var preview by mutableStateOf<File?>(null)
    var pending by mutableStateOf<Node?>(null)
    var selection by mutableStateOf<Node?>(null)
    var moving by mutableStateOf(false)
    private var job:Job?=null
    private var load:Job?=null
    @Volatile private var network:Call?=null
    fun cancel(){job?.cancel();network?.cancel();progress=-1f}
    fun reset(){cancel();load?.cancel();entries=emptyList();folder="";retry=null;preview=null;pending=null;selection=null}
    fun list(path:String=folder){
        val client=state.link?:return
        load?.cancel()
        load=scope.launch{
            try{
                val data=withContext(Dispatchers.IO){
                    val arr=JSONArray(client.post("files",obj("op" to "list","path" to path)))
                    List(arr.length()){i->
                        val j=arr.getJSONObject(i)
                        Node(j.getString("path"),j.getString("name"),j.getBoolean("dir"),j.getLong("size"),j.getLong("time"))
                    }
                }
                folder=path;entries=data
            }catch(e:Exception){state.error(e)}
        }
    }
    fun command(op:String,path:String,to:String=""){
        val client=state.link?:return
        scope.launch{
            try{
                withContext(Dispatchers.IO){client.post("files",obj("op" to op,"path" to path,"to" to to,"confirmed" to (op=="delete")))}
                selection=null;list()
            }catch(e:Exception){state.error(e)}
        }
    }
    fun remember(path:String,label:String,fav:Boolean=false){
        val pc=state.pc?:return
        val id=pc.pin+"|"+path+"|"+fav
        scope.launch{
            val row=Recent(id,pc.pin,path,label,System.currentTimeMillis(),fav)
            if(fav&&state.recent.value.any{it.id==id})state.records.forget(row)else state.records.remember(row)
        }
    }
    private fun start(name:String,resume:()->Unit,task:suspend (Link)->Unit){
        val client=state.link?:return
        if(job?.isActive==true)return
        progress=0f;title=name;retry=resume
        job=scope.launch{
            try{
                withContext(Dispatchers.IO){task(client)}
                retry=null;list()
                state.notice=state.t("Передача завершена","Transfer complete")
            }catch(e:Exception){if(isActive)state.error(e)}
            finally{network=null;progress=-1f}
        }
    }
    fun download(node:Node,target:Uri?=null){
        val pc=state.pc?:return
        val identity=listOf(pc.pin,node.path,node.time,node.size).joinToString("|")
        val key=MessageDigest.getInstance("SHA-256").digest(identity.toByteArray()).joinToString(""){"%02x".format(it)}
        start(node.name,{download(node,target)}){client->
            val dir=File(app.cacheDir,"preview/$key").apply{mkdirs()}
            require(node.name==File(node.name).name&&!node.name.startsWith('.'))
            val part=File(dir,".ordex.part")
            val offset=part.length()
            val req=client.request("read",mapOf("path" to node.path,"time" to node.time.toString(),"offset" to offset.toString())).build()
            val call=client.client.newCall(req);network=call
            call.execute().use {response->
                check(response.isSuccessful){"HTTP "+response.code}
                response.body.byteStream().use{input->
                    FileOutputStream(part,true).use{out->
                        var count=offset
                        val buf=ByteArray(131072)
                        while(true){
                            currentCoroutineContext().ensureActive()
                            val n=input.read(buf);if(n<0)break
                            out.write(buf,0,n);count+=n;progress=count.toFloat()/node.size.coerceAtLeast(1)
                        }
                    }
                }
            }
            check(part.length()==node.size)
            currentCoroutineContext().ensureActive()
            if(target!=null){
                val out=app.contentResolver.openOutputStream(target,"wt")?:throw IOException()
                out.use{part.inputStream().use{source->source.copyTo(it,131072)}}
                part.delete()
            }else{
                val dest=File(dir,node.name)
                check(part.renameTo(dest))
                preview=dest
            }
            remember(node.path,node.name)
        }
    }
    fun upload(uri:Uri,dir:String=folder,id:String=UUID.randomUUID().toString()){
        val resolver=app.contentResolver
        val meta=resolver.query(uri,arrayOf(OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE),null,null,null)?.use{c->
            if(!c.moveToFirst()||c.isNull(1)) null else c.getString(0) to c.getLong(1)
        }
        if(meta==null||meta.second<0||meta.first.contains('/')||meta.first.contains('\\')){
            state.notice=state.t("Неизвестен размер или имя","Unknown file size or name");return
        }
        val (name,total)=meta
        start(name,{upload(uri,dir,id)}){client->
            val path="$dir/$name"
            fun chunk(offset:Long,bytes:ByteArray,count:Int):Long {
                val req=client.request("write",mapOf("path" to path,"total" to total.toString(),"id" to id,"offset" to offset.toString()))
                    .post(bytes.toRequestBody(null,0,count)).build()
                val call=client.client.newCall(req);network=call
                return call.execute().use {response->
                    check(response.isSuccessful){"HTTP "+response.code}
                    org.json.JSONObject(response.body.string()).getLong("offset")
                }
            }
            var offset=chunk(0,byteArrayOf(),0)
            require(offset in 0..total)
            (resolver.openInputStream(uri)?:throw IOException()).use{input->
                var skip=offset
                while(skip>0){val n=input.skip(skip);if(n>0)skip-=n else {if(input.read()<0)throw EOFException();skip--}}
                val bytes=ByteArray(1024*1024)
                while(offset<total){
                    currentCoroutineContext().ensureActive()
                    val count=input.read(bytes,0,minOf(bytes.size.toLong(),total-offset).toInt())
                    if(count<=0)throw EOFException()
                    val next=chunk(offset,bytes,count)
                    check(next==offset+count);offset=next;progress=offset.toFloat()/total
                }
            }
            remember(path,name)
        }
    }
}
