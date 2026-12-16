package dev.ordex

import kotlin.math.*

data class Viewport(val width:Float,val height:Float,val aspect:Float,val zoom:Float=1f,val x:Float=0f,val y:Float=0f){
    val pictureW = min(width,height*aspect)*zoom
    val pictureH = pictureW/aspect
    val left = (width-pictureW)/2+x
    val top = (height-pictureH)/2+y
    fun map(px:Float,py:Float):Pair<Float,Float>? {
        if(pictureW<=0||pictureH<=0)return null
        val u=(px-left)/pictureW
        val v=(py-top)/pictureH
        return if(u in 0f..1f && v in 0f..1f)u to v else null
    }
    fun pinch(px:Float,py:Float,factor:Float,dx:Float,dy:Float):Viewport {
        val z=(zoom*factor).coerceIn(1f,5f)
        if(z==1f)return Viewport(width,height,aspect)
        val next=copy(zoom=z)
        val mx=max(0f,(next.pictureW-width)/2)
        val my=max(0f,(next.pictureH-height)/2)
        return next.copy(x=((x+width/2-px)*z/zoom+px-width/2+dx).coerceIn(-mx,mx),
            y=((y+height/2-py)*z/zoom+py-height/2+dy).coerceIn(-my,my))
    }
}
fun privateIP(ip:String):Boolean {
    val p=ip.split('.')
    if(p.size!=4||p.any{it.toIntOrNull()?.let { n->n !in 0..255 || n.toString()!=it }!=false})return false
    return p[0]=="10"||p[0]=="192"&&p[1]=="168"||p[0]=="172"&&p[1].toInt() in 16..31
}
fun hotkey(value:String):List<Int>{
    val keys=mapOf("CTRL" to 17,"SHIFT" to 16,"ALT" to 18,"WIN" to 91,"ESC" to 27,"TAB" to 9,
        "ENTER" to 13,"SPACE" to 32,"DEL" to 46,"HOME" to 36,"END" to 35,"LEFT" to 37,"RIGHT" to 39,"UP" to 38,"DOWN" to 40)
    return value.uppercase().split('+').map{
        val k=it.trim()
        keys[k]?:when {
            k.matches(Regex("[A-Z0-9]"))->k.first().code
            k.matches(Regex("F([1-9]|1[0-2])"))->111+k.drop(1).toInt()
            else->throw IllegalArgumentException(value)
        }
    }.also{require(it.size in 1..6)}
}
