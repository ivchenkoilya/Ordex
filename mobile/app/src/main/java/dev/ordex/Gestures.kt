package dev.ordex

import android.view.*
import kotlin.math.*

class Gestures(val vm:Controller,val view:View,val stream:ScreenStream?,val direct:Boolean,val demo:((String)->Unit)?=null){
    private var lastX=0f;private var lastY=0f
    private var firstX=0f;private var firstY=0f
    private var distance=0f
    private var moved=false;private var drag=false;private var multi=false;private var pinch=false
    private var wheel=0f;private var rx=0f;private var ry=0f
    private var start=0L
    private val density=view.resources.displayMetrics.density
    private fun emit(action:String,vararg fields:Pair<String,Any>){
        if(demo!=null)demo.invoke(action)else if(vm.has(2))vm.send(action,*fields)
    }
    private fun point(x:Float,y:Float):Boolean{
        val pos=stream?.geometry?.map(x,y)?:return false
        emit("point","x" to pos.first,"y" to pos.second,"monitor" to vm.monitor)
        return true
    }
    private fun click(id:Int){
        if(vm.pref("haptic")!="off")view.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY)
        emit("click","button" to id)
    }
    fun handle(e:MotionEvent):Boolean{
        val x=e.x;val y=e.y
        if(e.isFromSource(InputDevice.SOURCE_MOUSE)){
            if(stream!=null)point(x,y)
            val button=when(e.actionButton){MotionEvent.BUTTON_SECONDARY->1;MotionEvent.BUTTON_TERTIARY->2;else->0}
            when(e.actionMasked){
                MotionEvent.ACTION_BUTTON_PRESS->emit("down","button" to button)
                MotionEvent.ACTION_BUTTON_RELEASE->emit("up","button" to button)
                MotionEvent.ACTION_SCROLL->emit("wheel","dy" to (e.getAxisValue(MotionEvent.AXIS_VSCROLL)*120).roundToInt())
                MotionEvent.ACTION_DOWN->if(e.buttonState==MotionEvent.BUTTON_PRIMARY)emit("down","button" to 0)
                MotionEvent.ACTION_UP->emit("up","button" to 0)
            }
            return true
        }
        when(e.actionMasked){
            MotionEvent.ACTION_DOWN->{
                lastX=x;lastY=y;firstX=x;firstY=y;start=e.eventTime
                moved=false;multi=false;drag=false;pinch=false;wheel=0f
            }
            MotionEvent.ACTION_POINTER_DOWN->{
                multi=true
                if(drag){emit("up");drag=false}
                distance=hypot(e.getX(0)-e.getX(1),e.getY(0)-e.getY(1))
                lastX=(x+e.getX(1))/2;lastY=(y+e.getY(1))/2
            }
            MotionEvent.ACTION_MOVE->{
                if(multi){
                    if(e.pointerCount<2)return true
                    val cx=(x+e.getX(1))/2;val cy=(y+e.getY(1))/2
                    val d=hypot(x-e.getX(1),y-e.getY(1))
                    if(abs(d-distance)>6*density&&stream!=null)pinch=true
                    if(pinch||direct&&(stream?.geometry?.zoom?:1f)>1f){
                        stream?.pinch(lastX,lastY,if(pinch&&distance>0)d/distance else 1f,cx-lastX,cy-lastY)
                        distance=d;moved=true
                    }else{
                        wheel+=cy-lastY
                        if(abs(wheel)>9*density){emit("wheel","dy" to (wheel*5/density).roundToInt());wheel=0f;moved=true}
                    }
                    lastX=cx;lastY=cy;return true
                }
                if(!moved&&hypot(x-firstX,y-firstY)<5*density)return true
                if(!moved&&(direct||e.eventTime-start>380)){
                    if(!direct||point(firstX,firstY)){emit("down");drag=true}
                }
                moved=true
                if(direct)point(x,y)else {
                    val dx=(x-lastX)/density;val dy=(y-lastY)/density
                    val speed=vm.pref("sensitivity","1.5").toFloat()*(if(vm.pref("accel")=="off")1f else 1f+min(hypot(dx,dy)/14,2f))
                    rx+=dx*speed;ry+=dy*speed
                    val ix=rx.roundToInt();val iy=ry.roundToInt();rx-=ix;ry-=iy
                    if(ix!=0||iy!=0)emit("move","x" to ix,"y" to iy)
                }
                lastX=x;lastY=y
            }
            MotionEvent.ACTION_UP->{
                if(drag)emit("up")
                else if(!moved){
                    if(multi)click(1)
                    else if(!direct||point(x,y))click(if(direct&&e.eventTime-start>450)1 else 0)
                }
                drag=false
            }
            MotionEvent.ACTION_CANCEL->{if(drag)emit("up");drag=false}
        }
        return true
    }
}
