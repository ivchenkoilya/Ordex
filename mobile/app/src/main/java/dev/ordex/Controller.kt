package dev.ordex

import android.app.Application
import android.os.Build
import android.os.SystemClock
import androidx.compose.runtime.*
import androidx.datastore.preferences.core.*
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import androidx.room.Room
import kotlinx.coroutines.*
import kotlinx.coroutines.flow.*
import okhttp3.*
import org.json.JSONObject

class Controller(val app:Application):AndroidViewModel(app){
    val db=Room.databaseBuilder(app,OrdexDb::class.java,"devices.db").build()
    val records=db.records()
    val computers=records.all().stateIn(viewModelScope,SharingStarted.Eagerly,emptyList())
    val recent=records.recent().stateIn(viewModelScope,SharingStarted.Eagerly,emptyList())
    val prefs=app.settings.data.stateIn(viewModelScope,SharingStarted.Eagerly,emptyPreferences())
    fun pref(key:String,default:String="")=prefs.value[stringPreferencesKey(key)]?:default
    fun save(key:String,value:Any){viewModelScope.launch {app.settings.edit{it[stringPreferencesKey(key)]=value.toString()}}}
    fun t(ru:String,en:String)=if(pref("lang")=="en")en else ru
    var notice by mutableStateOf("")
    var tab by mutableIntStateOf(0)
    var address by mutableStateOf("")
    val nearby=mutableStateMapOf<String,String>()
    var pc by mutableStateOf<Pc?>(null)
    var connected by mutableStateOf(false)
    var connecting by mutableStateOf(false)
    var info by mutableStateOf(JSONObject())
    var stats by mutableStateOf(JSONObject())
    val samples=mutableStateListOf<Double>()
    var latency by mutableLongStateOf(-1L)
    var clipboard by mutableStateOf<String?>(null)
    var monitor by mutableIntStateOf(0)
    var fullscreen by mutableStateOf(false)
    var link by mutableStateOf<Link?>(null)
    var image by mutableStateOf<android.graphics.Bitmap?>(null)
    var manualDisconnect=false
    private var socket:WebSocket?=null
    private var attempt:Job?=null
    private var heartbeat:Job?=null
    private var retry:Job?=null
    private var serial=0
    var active=true
    val transfer=Transfers(this,viewModelScope)
    init {
        scan()
        viewModelScope.launch{
            val p=app.settings.data.first()
            val last=p[stringPreferencesKey("last")]
            if(last!=null&&!manualDisconnect&&active&&p[stringPreferencesKey("auto")]!="false")
                records.all().first().firstOrNull{it.pin==last}?.let{connect(it)}
        }
    }
    fun has(mask:Int)=connected&&info.optInt("rights") and mask==mask
    fun scan(){
        nearby.clear()
        viewModelScope.launch(Dispatchers.IO){runCatching{discover{ip,title->viewModelScope.launch{nearby[ip]=title}}}}
    }
    fun wakePc(item:Pc)=viewModelScope.launch {
        runCatching{withContext(Dispatchers.IO){wake(item.mac)}}.onSuccess{notice=t("Пакет пробуждения отправлен","Wake packet sent")}.onFailure{error(it)}
    }
    fun error(e:Throwable){if(e !is CancellationException)notice=e.message?:e.javaClass.simpleName}
    fun pair(raw:String){
        if(connecting||connected)return
        manualDisconnect=false;connecting=true
        attempt=viewModelScope.launch {
            try{
                val q=JSONObject(raw)
                require(q.getInt("v")==1)
                val ip=address.ifBlank{q.getString("ip")}.trim()
                val pin=q.getString("pin")
                val name=q.getString("name").take(50)
                require(q.getString("code").length==44)
                notice=t("Подтверди подключение на компьютере","Approve on the computer")
                val item=withContext(Dispatchers.IO){
                    val l=Link(ip,pin)
                    try {
                        val response=JSONObject(l.post("pair",obj("name" to Build.MODEL,"code" to q.getString("code"))))
                        Pc(pin,name,ip,q.optString("mac"),Vault.seal(response.getString("token"),pin),System.currentTimeMillis())
                    }finally{l.close()}
                }
                records.save(item);connecting=false;notice="";connect(item)
            }catch(e:Exception){connecting=false;if(e !is CancellationException)notice=t("Сопряжение отклонено. Обнови QR и проверь адрес.","Pairing failed. Refresh the QR and check the address.")+" "+e.message}
        }
    }
    fun connect(item:Pc){
        if(!active)return
        clear();manualDisconnect=false;pc=item;connecting=true
        val id=serial
        attempt=viewModelScope.launch{
            try{
                val endpoint=withContext(Dispatchers.IO){Link(item.ip,item.pin,Vault.open(item))}
                if(id!=serial){endpoint.close();return@launch}
                link=endpoint
                socket=endpoint.client.newWebSocket(endpoint.request("control").build(),object:WebSocketListener(){
                    override fun onMessage(webSocket:WebSocket,text:String){
                        viewModelScope.launch{if(id==serial)runCatching{handle(JSONObject(text),item)}.onFailure{error(it)}}
                    }
                    override fun onFailure(webSocket:WebSocket,t:Throwable,response:Response?){lost(id,response?.code==403)}
                    override fun onClosing(webSocket:WebSocket,code:Int,reason:String){lost(id,false)}
                })
            }catch(e:Exception){if(id==serial){clear();error(e)}}
        }
    }
    private fun handle(j:JSONObject,item:Pc){
        when(j.getString("op")){
            "hello"->{
                info=j;connected=true;connecting=false;notice="";monitor=0
                save("last",item.pin)
                viewModelScope.launch{records.save(item.copy(last=System.currentTimeMillis()))}
                heartbeat=viewModelScope.launch{
                    var ticks=0
                    while(isActive){send("ping","stamp" to SystemClock.elapsedRealtime());if(ticks++%2==0)send("stats");delay(1000)}
                }
            }
            "pong"->latency=SystemClock.elapsedRealtime()-j.getLong("stamp")
            "stats"->{
                stats=j
                j.optJSONObject("pc")?.optDouble("cpu")?.takeIf{it.isFinite()}?.let{samples.add(it);if(samples.size>60)samples.removeAt(0)}
            }
            "clip"->clipboard=j.optString("text")
        }
    }
    private fun lost(id:Int,revoked:Boolean){
        viewModelScope.launch{
            if(id!=serial)return@launch
            clear()
            notice=if(revoked)t("Доступ отозван. Подключись заново по QR.","Access revoked. Pair again.")
                else t("Соединение потеряно. Проверь Wi-Fi и доступ на ПК.","Connection lost. Check Wi-Fi and desktop access.")
            if(!revoked&&!manualDisconnect&&active&&pref("auto")!="false"){
                retry=viewModelScope.launch{delay(4000);pc?.let{connect(it)}}
            }
        }
    }
    private fun clear(){
        serial++;retry?.cancel();heartbeat?.cancel();attempt?.cancel()
        transfer.reset();held.clear()
        socket?.cancel();socket=null;link?.close();link=null
        connected=false;connecting=false;latency=-1;stats=JSONObject();info=JSONObject();samples.clear();image=null;clipboard=null;fullscreen=false
    }
    fun forget(item:Pc){viewModelScope.launch{records.remove(item);recent.value.filter{it.pc==item.pin}.forEach{records.forget(it)}}}
    fun rename(item:Pc,name:String){viewModelScope.launch{val next=item.copy(name=name);records.save(next);if(pc?.pin==item.pin)pc=next}}
    fun disconnect(){manualDisconnect=true;save("last","");clear();pc=null;tab=0;notice=""}
    fun background(){active=false;clear()}
    fun foreground(){active=true;if(!connected&&!connecting&&!manualDisconnect&&pref("auto")!="false")pc?.let{connect(it)}}
    override fun onCleared(){clear();db.close()}
    fun send(op:String,vararg fields:Pair<String,Any>){
        if(connected)socket?.send(obj("op" to op,*fields).toString())
    }
    fun key(code:Int,down:Boolean)=send("key","key" to code,"down" to down)
    val held=mutableStateListOf<Int>()
    fun keys(keys:List<Int>){
        val press=keys.filter{it !in held}
        press.forEach{key(it,true)};press.asReversed().forEach{key(it,false)}
    }
    fun reset(){held.clear();send("release")}
    fun type(text:String){
        val id=serial
        viewModelScope.launch {
            var start=0
            while(start<text.length&&serial==id&&has(2)){
                var end=minOf(start+4000,text.length)
                if(end<text.length&&text[end-1].isHighSurrogate())end--
                while(serial==id&&(socket?.queueSize()?:0)>131072)delay(20)
                if(id!=serial)return@launch
                send("text","text" to text.substring(start,end))
                start=end
                delay(10)
            }
        }
    }
    fun action(value:String,confirmed:Boolean=false,index:Int=0)=send("action","action" to value,"confirmed" to confirmed,"index" to index)
}
