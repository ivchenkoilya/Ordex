package dev.ordex

import android.content.*
import android.graphics.Bitmap
import android.provider.MediaStore
import android.view.View
import android.widget.FrameLayout
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.platform.*
import androidx.compose.ui.focus.*
import androidx.compose.ui.unit.*
import androidx.compose.ui.viewinterop.AndroidView
import kotlinx.coroutines.delay

@Composable fun VideoPanel(home:Boolean,direct:Boolean,modifier:Modifier,callback:(ScreenStream?)->Unit={}){
    val vm=Current.current
    val locked=pref("lock")=="1"
    key(vm.link,home,vm.monitor,pref("fps"),pref("height"),pref("fast"),pref("adapt"),pref("avc")){
        var panel by remember{mutableStateOf<ScreenStream?>(null)}
        var frame by remember{mutableStateOf<FrameLayout?>(null)}
        Box(modifier){
            AndroidView(factory={context->FrameLayout(context).also{v->
                frame=v;panel=ScreenStream(vm,v,vm.monitor,home);callback(panel)
            }},modifier=Modifier.fillMaxSize())
            if(!home&&pref("metrics","1")=="1"){
                Text(panel?.report.orEmpty()+"   "+(if(vm.latency>=0)vm.latency.toString()+" ms" else ""),
                    Modifier.align(Alignment.TopStart).background(Color.Black.copy(.7f)).padding(5.dp),fontSize=10.sp,color=Color.White)
            }
        }
        DisposableEffect(frame,direct,locked){
            val target=frame
            if(target!=null&&!home&&!locked){
                val gestures=Gestures(vm,target,panel,direct)
                target.setOnTouchListener{_,event->gestures.handle(event)}
                target.setOnGenericMotionListener{_,event->gestures.handle(event)}
            }
            onDispose{target?.setOnTouchListener(null);target?.setOnGenericMotionListener(null);vm.reset()}
        }
        DisposableEffect(Unit){onDispose{panel?.stop();callback(null)}}
    }
}
@Composable fun Pad(modifier:Modifier,demo:((String)->Unit)?=null){
    val vm=Current.current
    val text=t("Тачпад","Touchpad")
    Box(modifier.background(colors.surfaceVariant,Shape),contentAlignment=Alignment.Center){
        Text(text,color=colors.onSurfaceVariant)
        AndroidView(factory={ctx->View(ctx).apply{
            val g=Gestures(vm,this,null,false,demo)
            setOnTouchListener{_,e->g.handle(e)}
        }},modifier=Modifier.fillMaxSize())
    }
}
private fun capture(vm:Controller,bitmap:Bitmap){
    val resolver=vm.app.contentResolver
    val uri=resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI,ContentValues().apply{
        put(MediaStore.Images.Media.DISPLAY_NAME,"ORDEX-"+System.currentTimeMillis()+".png")
        put(MediaStore.Images.Media.MIME_TYPE,"image/png")
    })?:return
    resolver.openOutputStream(uri)?.use{bitmap.compress(Bitmap.CompressFormat.PNG,100,it)}
    vm.notice=vm.t("Сохранено в галерею","Saved to gallery")
}
@Composable fun Remote(){
    val vm=Current.current
    val direct=pref("pointer","direct")=="direct"
    val locked=pref("lock")=="1"
    val left=pref("side")=="left"
    val full=vm.fullscreen
    val landscape=LocalConfiguration.current.screenWidthDp>LocalConfiguration.current.screenHeightDp
    var stream by remember{mutableStateOf<ScreenStream?>(null)}
    var keys by remember{mutableStateOf(false)}
    var options by remember{mutableStateOf(false)}
    var show by remember{mutableStateOf(true)}
    var guide by remember{mutableStateOf(vm.pref("trained")!="1"&&vm.has(2))}
    LaunchedEffect(full,show,keys,options){if(full&&show&&!keys&&!options){delay(4500);show=false}}
    DisposableEffect(Unit){onDispose{vm.reset();vm.fullscreen=false}}
    if(guide)Guide{guide=false;vm.save("trained","1")}
    if(!vm.has(1)&&!vm.has(2)){Page{Note(t("Разреши экран или ввод на ПК.","Allow screen or input on the PC."))};return}
    val monitors=vm.info.optJSONArray("monitors")?.length()?:1
    val buttons:@Composable ()->Unit={
        if(!locked&&vm.has(2)){
            listOf(t("ЛКМ","LMB"),t("ПКМ","RMB"),t("СКМ","MMB")).forEachIndexed{i,name->Act(name){vm.send("click","button" to i)}}
            Act("↑"){vm.send("wheel","dy" to 120)};Act("↓"){vm.send("wheel","dy" to -120)}
            if(vm.has(1))Act(if(direct)"Direct" else "Pad"){vm.save("pointer",if(direct)"pad" else "direct")}
        }
        Act(if(full)"↙" else "⛶"){vm.fullscreen=!full;show=true}
        Act(if(locked)t("Вкл.","Unlock")else t("Блок.","Lock")){vm.reset();keys=false;vm.save("lock",if(locked)"0" else "1")}
        Act("•••"){options=!options}
    }
    Column(Modifier.fillMaxSize()){
        Row(Modifier.fillMaxWidth().weight(1f)){
            val bar:@Composable ()->Unit={
                Column(Modifier.fillMaxHeight().verticalScroll(rememberScrollState()).padding(4.dp).alpha(pref("opacity","1").toFloat()),verticalArrangement=Arrangement.spacedBy(4.dp)){buttons()}
            }
            if(landscape&&show&&left)bar()
            Box(Modifier.weight(1f).fillMaxHeight()){
                if(vm.has(1))VideoPanel(false,direct,Modifier.fillMaxSize()){stream=it}
                else if(!locked)Pad(Modifier.fillMaxSize())
                if(!show)Act("•••",false,Modifier.align(if(left)Alignment.BottomStart else Alignment.BottomEnd).alpha(.7f)){show=true}
                else if(vm.has(2)&&!locked)Act("⌨",true,Modifier.align(if(left)Alignment.BottomStart else Alignment.BottomEnd).padding(10.dp).alpha(pref("opacity","1").toFloat())){keys=!keys}
            }
            if(landscape&&show&&!left)bar()
        }
        if(!landscape&&show){
            if(!keys&&!full&&!locked&&vm.has(1)&&vm.has(2))Pad(Modifier.fillMaxWidth().height(135.dp).padding(7.dp))
            Box(Modifier.padding(6.dp).alpha(pref("opacity","1").toFloat())){Strip{buttons()}}
        }
        if(keys&&!locked)KeyPanel{keys=false}
    }
    if(options)AlertDialog(onDismissRequest={options=false},title={Text(t("Сеанс","Session"))},
        text={Column(Modifier.verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(9.dp)){
            if(monitors>1)Strip{repeat(monitors){i->Act("PC "+(i+1),vm.monitor==i){vm.monitor=i}}}
            VideoOptions()
            if(vm.has(1))Strip{
                Act("1×"){stream?.reset()}
                Act(t("Снимок","Screenshot")){stream?.snapshot()?.let{b->runCatching{capture(vm,b)}.onFailure{vm.error(it)}}}
            }
            if(vm.has(32))Actions()
            Act(t("Жесты","Gestures")){guide=true;options=false}
        }},confirmButton={TextButton({options=false}){Text("OK")}})
}
@Composable fun VideoOptions(){
    Choice(t("Разрешение","Resolution"),"height",listOf("480" to "480p","720" to "720p","1080" to "1080p","0" to t("Исходное","Native")),"720")
    Choice("FPS","fps",listOf("15" to "15","30" to "30","60" to "60"),"30")
    Choice(t("Приоритет JPEG","JPEG priority"),"fast",listOf("1" to t("Скорость","Speed"),"0" to t("Качество","Quality")),"1")
    Toggle(t("Адаптация JPEG","Adaptive JPEG"),"adapt",true)
    Toggle("NVENC / MediaCodec","avc",true)
    Toggle(t("Статистика","Stream statistics"),"metrics",true)
}
@Composable fun KeyPanel(close:()->Unit){
    val vm=Current.current
    var text by remember{mutableStateOf("")}
    val focus=remember{FocusRequester()}
    LaunchedEffect(Unit){focus.requestFocus()}
    val shortcuts=listOf("Ctrl+C","Ctrl+V","Ctrl+Z","Ctrl+A","Alt+Tab","Alt+F4","Win+D","Win+E","Win+L")
    val extra=pref("shortcuts").lines().filter{it.contains("|")}
    DisposableEffect(Unit){onDispose{vm.reset()}}
    Column(Modifier.background(colors.surface).padding(5.dp).heightIn(max=190.dp).verticalScroll(rememberScrollState())){
        Row(verticalAlignment=Alignment.CenterVertically){
            OutlinedTextField(text,{text=it},Modifier.weight(1f).focusRequester(focus),placeholder={Text(t("Текст Unicode","Unicode text"))},maxLines=3)
            Act("↗",true){if(text.isNotEmpty()){vm.type(text);text=""}}
            Act("×",onClick=close)
        }
        Strip{
            listOf("Ctrl" to 17,"Alt" to 18,"Shift" to 16,"Win" to 91).forEach{(n,k)->
                Act(n,k in vm.held){if(vm.held.remove(k))vm.key(k,false)else{vm.held.add(k);vm.key(k,true)}}
            }
            (listOf("Esc" to 27,"Tab" to 9,"⌫" to 8,"Enter" to 13,"Del" to 46,"Caps" to 20,"←" to 37,"↑" to 38,"↓" to 40,"→" to 39,"Home" to 36,"End" to 35,"PgUp" to 33,"PgDn" to 34)+(1..12).map{"F$it" to 111+it}).forEach{(n,k)->Act(n){vm.keys(listOf(k))}}
            ('A'..'Z').forEach{c->Act(c.toString()){vm.keys(listOf(c.code))}}
        }
        Strip{
            shortcuts.forEach{name->Act(name){vm.keys(hotkey(name))}}
            extra.sorted().forEach{row->Act(row.replace("|"," · ")){vm.keys(hotkey(row.substringAfter('|')))}}
            if(vm.has(128)){
                Act(t("В буфер ПК","To PC clipboard")){if(text.isNotBlank())vm.send("clip","text" to text.take(12000))}
                Act(t("Из буфера ПК","Read PC clipboard")){vm.send("clip","get" to true)}
            }
        }
        vm.clipboard?.let{value->LaunchedEffect(value){text=value;vm.clipboard=null}}
    }
}
@Composable fun Guide(close:()->Unit){
    var action by remember{mutableStateOf("")}
    AlertDialog(onDismissRequest=close,title={Text(t("Попробуй жесты","Practice gestures"))},text={
        Column(Modifier.verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(12.dp)){
            Note(t("Касание — клик. Два касания — двойной клик. Два пальца — правая кнопка или прокрутка. Удерживай и веди, чтобы перетащить.","Tap to click. Tap twice to double-click. Use two fingers to right-click or scroll. Hold and move to drag."))
            Pad(Modifier.fillMaxWidth().height(140.dp)){action=it}
            Text(when(action){"move"->t("Движение","Move");"down"->t("Захват","Drag");"up"->t("Отпускание","Release");"click"->t("Нажатие","Click");"wheel"->t("Прокрутка","Scroll");else->t("Потренируйся здесь","Practice here")},color=colors.primary)
            Note(t("На экране ПК разведи два пальца для увеличения. В Direct удержание открывает меню, движение перетаскивает объект.","Pinch to zoom on the screen. In Direct mode hold for a menu, or drag an object."))
        }
    },confirmButton={TextButton(close){Text(t("Готово","Done"))}})
}
