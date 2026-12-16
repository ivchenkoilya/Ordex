package dev.ordex

import okhttp3.*
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.net.*
import java.security.MessageDigest
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.TimeUnit
import javax.net.ssl.*

const val PORT=45921
val json="application/json".toMediaType()
fun obj(vararg values:Pair<String,Any>):JSONObject=JSONObject().apply{values.forEach{put(it.first,it.second)}}
private class Pinned(val expected:String):X509TrustManager{
    override fun getAcceptedIssuers()=emptyArray<X509Certificate>()
    override fun checkClientTrusted(chain:Array<out X509Certificate>?,authType:String?)=throw CertificateException()
    override fun checkServerTrusted(chain:Array<out X509Certificate>?,authType:String?){
        val leaf=chain?.firstOrNull()?:throw CertificateException()
        leaf.checkValidity()
        val actual=MessageDigest.getInstance("SHA-256").digest(leaf.publicKey.encoded)
        val pinned=expected.chunked(2).map{it.toInt(16).toByte()}.toByteArray()
        if(!MessageDigest.isEqual(pinned,actual))throw CertificateException("ORDEX key mismatch")
    }
}
class Link(val ip:String,pin:String,val token:String=""){
    init{require(privateIP(ip)&&pin.matches(Regex("[0-9A-F]{64}")))}
    private val trust=Pinned(pin)
    private val tls=SSLContext.getInstance("TLS").apply{init(null,arrayOf(trust),null)}
    val client=OkHttpClient.Builder().proxy(Proxy.NO_PROXY).sslSocketFactory(tls.socketFactory,trust)
        .hostnameVerifier{host,session->
            host==ip&&runCatching{trust.checkServerTrusted(arrayOf(session.peerCertificates.first() as X509Certificate),"RSA")}.isSuccess
        }.followRedirects(false).followSslRedirects(false).retryOnConnectionFailure(false)
        .connectTimeout(4,TimeUnit.SECONDS).readTimeout(45,TimeUnit.SECONDS).pingInterval(5,TimeUnit.SECONDS).build()
    fun request(path:String,params:Map<String,String> = emptyMap()):Request.Builder {
        val url=HttpUrl.Builder().scheme("https").host(ip).port(PORT).addPathSegment(path)
        params.forEach{(key,value)->url.addQueryParameter(key,value)}
        return Request.Builder().url(url.build()).apply{if(token.isNotEmpty())header("Authorization","Bearer $token")}
    }
    fun post(endpoint:String,data:JSONObject):String{
        val req=request(endpoint).post(data.toString().toRequestBody(json)).build()
        return client.newCall(req).execute().use{check(it.isSuccessful){"HTTP ${it.code}"};it.body.string()}
    }
    fun close(){client.dispatcher.cancelAll();client.connectionPool.evictAll()}
}
fun broadcastAddresses():List<InetAddress> = NetworkInterface.getNetworkInterfaces().toList()
    .flatMap{it.interfaceAddresses}.filter{privateIP(it.address.hostAddress.orEmpty())}.mapNotNull{it.broadcast}
    .plus(InetAddress.getByName("255.255.255.255")).distinct()
fun discover(found:(String,String)->Unit){
    DatagramSocket().use { socket->
        socket.broadcast=true;socket.soTimeout=500
        val data="ORDEX?".toByteArray()
        broadcastAddresses().forEach{runCatching{socket.send(DatagramPacket(data,data.size,it,PORT))}}
        val until=System.currentTimeMillis()+2500
        while(System.currentTimeMillis()<until){
            val packet=DatagramPacket(ByteArray(256),256)
            try{socket.receive(packet)}catch(_:SocketTimeoutException){continue}
            val parts=String(packet.data,0,packet.length).split(' ')
            if(parts.size==3&&parts[0]=="ORDEX/1"&&privateIP(parts[2])&&parts[2]==packet.address.hostAddress)
                found(parts[2],parts[1].take(48))
        }
    }
}
fun wake(mac:String){
    require(mac.matches(Regex("[a-fA-F0-9]{12}")))
    val raw=mac.chunked(2).map{it.toInt(16).toByte()}
    val bytes=ByteArray(102){if(it<6)0xff.toByte() else raw[(it-6)%6]}
    DatagramSocket().use {socket->socket.broadcast=true; broadcastAddresses().forEach{socket.send(DatagramPacket(bytes,bytes.size,it,9))}}
}
