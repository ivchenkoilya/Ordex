package dev.ordex

import android.graphics.*
import android.media.*
import android.os.*
import android.view.*
import android.widget.*
import androidx.compose.runtime.*
import okhttp3.*
import okio.ByteString
import org.json.JSONObject
import java.util.concurrent.atomic.AtomicBoolean

class ScreenStream(val state:Controller,val container:FrameLayout,val monitor:Int,val home:Boolean){
    private val ui=Handler(Looper.getMainLooper())
    private val texture=TextureView(container.context)
    private val photo=ImageView(container.context).apply{scaleType=ImageView.ScaleType.FIT_XY}
    private var socket:WebSocket?=null
    private var decoder:MediaCodec?=null
    private var surface:Surface?=null
    private val alive=AtomicBoolean(true)
    private var codec=""
    private var frames=0
    private var bytes=0L
    private var since=SystemClock.elapsedRealtime()
    private var fallback=false
    private var sequence=0
    var report by mutableStateOf("")
    var geometry by mutableStateOf(Viewport(1f,1f,16f/9))
    private fun layout(){
        val g=geometry
        listOf(texture,photo).forEach{
            it.layoutParams=FrameLayout.LayoutParams(g.pictureW.toInt().coerceAtLeast(1),g.pictureH.toInt().coerceAtLeast(1))
            it.translationX=g.left;it.translationY=g.top
        }
    }
    fun pinch(px:Float,py:Float,factor:Float,dx:Float,dy:Float){
        geometry=geometry.pinch(px,py,factor,dx,dy);layout()
    }
    fun reset(){geometry=Viewport(geometry.width,geometry.height,geometry.aspect);layout()}
    init{
        container.setBackgroundColor(Color.BLACK)
        container.addView(texture);container.addView(photo)
        container.addOnLayoutChangeListener{_,_,_,_,_,_,_,_,_->
            if(geometry.width!=container.width.toFloat()||geometry.height!=container.height.toFloat()){
                geometry=Viewport(container.width.toFloat(),container.height.toFloat(),geometry.aspect);layout()
            }
        }
        texture.surfaceTextureListener=object:TextureView.SurfaceTextureListener{
            override fun onSurfaceTextureAvailable(t:SurfaceTexture,w:Int,h:Int){
                surface=Surface(t);open()
            }
            override fun onSurfaceTextureSizeChanged(t:SurfaceTexture,w:Int,h:Int){}
            override fun onSurfaceTextureUpdated(t:SurfaceTexture){}
            override fun onSurfaceTextureDestroyed(t:SurfaceTexture):Boolean{stop();return true}
        }
    }
    @Synchronized private fun releaseCodec(){
        runCatching{decoder?.release()};decoder=null
    }
    fun stop(){
        alive.set(false);sequence++;socket?.cancel();releaseCodec();surface?.release();surface=null
    }
    private fun later(f:()->Unit){ui.post{if(alive.get())f()}}
    private val pending=AtomicBoolean(false)
    private fun open(){
        val client=state.link?:return
        if(!alive.get())return
        val id=++sequence
        val params=mapOf("height" to if(home)"480" else state.pref("height","720"),
            "fps" to if(home)"15" else state.pref("fps","30"),"monitor" to monitor.toString(),
            "fast" to state.pref("fast","1"),"auto" to state.pref("adapt","1"),
            "avc" to if(home||fallback)"0" else state.pref("avc","1"))
        fun reconnect(){
            if(!alive.get()||sequence!=id)return
            ui.postDelayed({if(alive.get()&&id==sequence&&state.connected)open()},900)
        }
        socket=client.client.newWebSocket(client.request("screen",params).build(),object:WebSocketListener(){
            override fun onMessage(webSocket:WebSocket,text:String){
                if(id!=sequence||!alive.get())return
                val j=JSONObject(text)
                val w=j.getInt("w");val h=j.getInt("h")
                codec=j.getString("codec")
                later{
                    geometry=Viewport(container.width.toFloat(),container.height.toFloat(),w.toFloat()/h)
                    layout();photo.visibility=if(codec=="avc")View.INVISIBLE else View.VISIBLE
                }
                releaseCodec()
                if(codec=="avc")runCatching{configure(w,h)}.onFailure{fallback=true;webSocket.cancel();reconnect()}
            }
            override fun onMessage(webSocket:WebSocket,bytes:ByteString){
                if(id!=sequence||!alive.get())return
                this@ScreenStream.bytes+=bytes.size
                if(codec=="avc"){
                    runCatching{decode(bytes.toByteArray())}.onFailure{fallback=true;webSocket.cancel();reconnect()}
                } else if(pending.compareAndSet(false,true)){
                    val raw=bytes.toByteArray()
                    val bitmap=BitmapFactory.decodeByteArray(raw,0,raw.size)
                    later{photo.setImageBitmap(bitmap);state.image=bitmap;pending.set(false)}
                    frames++
                }
                val now=SystemClock.elapsedRealtime()
                if(now-since>=1000){
                    val label="%s    %.1f FPS    %.1f Mb/s".format(codec.uppercase(),frames*1000.0/(now-since),this@ScreenStream.bytes*.008/(now-since))
                    later{report=label}
                    frames=0;this@ScreenStream.bytes=0;since=now
                }
            }
            override fun onClosing(webSocket:WebSocket,code:Int,reason:String){reconnect()}
            override fun onFailure(webSocket:WebSocket,t:Throwable,response:Response?){reconnect()}
        })
    }
    @Synchronized private fun configure(w:Int,h:Int){
        check(alive.get())
        val d=MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC);decoder=d
        val fmt=MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC,w,h)
        val caps=d.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC)
        if(caps.isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency))fmt.setInteger(MediaFormat.KEY_LOW_LATENCY,1)
        d.configure(fmt,surface,null,0);d.start()
    }
    @Synchronized private fun decode(data:ByteArray){
        val d=decoder?:return
        val idx=d.dequeueInputBuffer(12000)
        if(idx>=0){
            d.getInputBuffer(idx)!!.apply{clear();put(data)}
            d.queueInputBuffer(idx,0,data.size,System.nanoTime()/1000,0)
        }
        val info=MediaCodec.BufferInfo()
        while(true){
            val out=d.dequeueOutputBuffer(info,0)
            if(out==MediaCodec.INFO_TRY_AGAIN_LATER)break
            if(out>=0){d.releaseOutputBuffer(out,true);frames++}
        }
    }
    fun snapshot():Bitmap?=if(codec=="avc")texture.bitmap else state.image
}
