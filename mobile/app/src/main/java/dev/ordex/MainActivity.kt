package dev.ordex

import android.os.Bundle
import android.view.KeyEvent
import androidx.activity.*
import androidx.activity.compose.*
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.*
import androidx.compose.ui.geometry.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.*
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.core.view.*
import androidx.lifecycle.lifecycleScope
import com.journeyapps.barcodescanner.*
import kotlinx.coroutines.*
import java.text.DateFormat
import java.util.Date

class MainActivity:ComponentActivity(){
    val vm:Controller by viewModels()
    private var stop:Job?=null
    override fun onCreate(savedInstanceState:Bundle?){
        super.onCreate(savedInstanceState);enableEdgeToEdge()
        setContent{
            val prefs by vm.prefs.collectAsState()
            val light=prefs[androidx.datastore.preferences.core.stringPreferencesKey("light")]=="1"
            val full=vm.fullscreen
            LaunchedEffect(full,light){
                val bars=WindowCompat.getInsetsController(window,window.decorView)
                bars.isAppearanceLightStatusBars=light;bars.isAppearanceLightNavigationBars=light
                bars.systemBarsBehavior=WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                if(full)bars.hide(WindowInsetsCompat.Type.systemBars())else bars.show(WindowInsetsCompat.Type.systemBars())
            }
            MaterialTheme(colorScheme=if(light)Day else Night){
                CompositionLocalProvider(Current provides vm,Options provides prefs){Root()}
            }
        }
    }
    override fun onStart(){super.onStart();stop?.cancel();vm.foreground()}
    override fun onPause(){vm.reset();super.onPause()}
    override fun onStop(){
        super.onStop()
        stop=lifecycleScope.launch{delay(30000);if(vm.transfer.progress<0)vm.background()}
    }
    override fun dispatchKeyEvent(event:KeyEvent):Boolean{
        if(vm.tab==1&&vm.has(2)&&event.device?.isVirtual==false&&vm.pref("lock")!="1"){
            val vk=when(val code=event.keyCode){
                in 29..54->code-29+65
                in 7..16->code-7+48
                in 131..142->code-131+112
                else->mapOf(111 to 27,61 to 9,62 to 32,66 to 13,67 to 8,112 to 46,113 to 17,114 to 17,57 to 18,58 to 18,59 to 16,60 to 16,117 to 91,118 to 91,19 to 38,20 to 40,21 to 37,22 to 39,122 to 36,123 to 35,92 to 33,93 to 34,115 to 20,55 to 188,56 to 190,69 to 189,70 to 187,73 to 220,74 to 186,75 to 222,76 to 191,71 to 219,72 to 221)[code]
            }
            if(vk!=null){vm.key(vk,event.action==KeyEvent.ACTION_DOWN);return true}
        }
        return super.dispatchKeyEvent(event)
    }
}
val Night=darkColorScheme(background=Color(0xff0a0b0f),surface=Color(0xff15161c),surfaceVariant=Color(0xff21232c),
    onSurface=Color(0xfff4f5fb),onBackground=Color(0xfff4f5fb),onSurfaceVariant=Color(0xffa4a8ba),outline=Color(0xff383b48),
    primary=Color(0xff839fff),onPrimary=Color.White,error=Color(0xffff7584))
val Day=lightColorScheme(background=Color(0xfff1f2f7),surface=Color.White,surfaceVariant=Color(0xffe6e9f2),
    onSurface=Color(0xff13151f),onBackground=Color(0xff13151f),onSurfaceVariant=Color(0xff555a70),outline=Color(0xffc7ccda),
    primary=Color(0xff254eda),onPrimary=Color.White,error=Color(0xffb8203a))
val Blue=Color(0xff345de9)
val Shape=RoundedCornerShape(9.dp)
val Current=staticCompositionLocalOf<Controller>{error("ORDEX")}
val Options=compositionLocalOf{androidx.datastore.preferences.core.emptyPreferences()}
val colors @Composable get()=MaterialTheme.colorScheme
@Composable fun t(ru:String,en:String):String{Options.current;return Current.current.t(ru,en)}
@Composable fun pref(k:String,d:String="")=Options.current[androidx.datastore.preferences.core.stringPreferencesKey(k)]?:d
@Composable fun Heading(text:String)=Text(text,fontSize=23.sp,lineHeight=28.sp,fontWeight=FontWeight.SemiBold,letterSpacing=(-.5).sp)
@Composable fun Note(text:String)=Text(text,color=colors.onSurfaceVariant,fontSize=13.sp,lineHeight=19.sp)
@Composable fun Caption(text:String)=Text(text.uppercase(),fontSize=11.sp,letterSpacing=1.3.sp,fontWeight=FontWeight.Bold,color=colors.primary)
@Composable fun Panel(content:@Composable ColumnScope.()->Unit){
    Column(Modifier.fillMaxWidth().background(colors.surface,Shape).padding(16.dp),verticalArrangement=Arrangement.spacedBy(12.dp),content=content)
}
@Composable fun Act(text:String,primary:Boolean=false,modifier:Modifier=Modifier,onClick:()->Unit){
    Button(onClick,modifier.heightIn(min=46.dp),shape=RoundedCornerShape(7.dp),
        colors=ButtonDefaults.buttonColors(containerColor=if(primary)Blue else colors.surfaceVariant,contentColor=if(primary)Color.White else colors.onSurface),
        contentPadding=PaddingValues(horizontal=14.dp,vertical=9.dp)){Text(text,fontSize=14.sp,maxLines=2,overflow=TextOverflow.Ellipsis)}
}
@Composable fun Strip(body:@Composable RowScope.()->Unit){
    Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(7.dp),verticalAlignment=Alignment.CenterVertically,content=body)
}
@Composable fun Page(content:@Composable ColumnScope.()->Unit){
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal=18.dp,vertical=15.dp),verticalArrangement=Arrangement.spacedBy(15.dp),content=content)
}
@Composable fun Choice(label:String,key:String,values:List<Pair<String,String>>,default:String){
    val vm=Current.current;val active=pref(key,default)
    Note(label)
    Strip{values.forEach{(value,title)->Act(title,value==active){vm.save(key,value)}}}
}
@Composable fun Toggle(label:String,key:String,default:Boolean=false,on:String="1",off:String="0"){
    val vm=Current.current
    Row(Modifier.fillMaxWidth(),verticalAlignment=Alignment.CenterVertically){
        Text(label,Modifier.weight(1f),fontSize=15.sp)
        Switch(pref(key,if(default)on else off)==on,{vm.save(key,if(it)on else off)},colors=SwitchDefaults.colors(checkedTrackColor=Blue,checkedThumbColor=Color.White))
    }
}
@Composable fun NavMark(index:Int,tint:Color){
    Canvas(Modifier.size(23.dp)){
        val u=size.width/24
        val s=Stroke(1.7f*u,cap=StrokeCap.Round,join=StrokeJoin.Round)
        fun path(vararg points:Int){
            val p=Path();p.moveTo(points[0]*u,points[1]*u)
            for(i in 2 until points.size step 2)p.lineTo(points[i]*u,points[i+1]*u)
            drawPath(p,tint,style=s)
        }
        when(index){
            0->path(3,10,12,3,21,10,21,21,15,21,15,14,9,14,9,21,3,21,3,10)
            1->{drawRoundRect(tint,Offset(2*u,4*u),Size(20*u,13*u),CornerRadius(2*u),s);path(8,21,16,21);path(12,17,12,21)}
            2->path(2,5,9,5,11,8,22,8,22,20,2,20,2,5)
            3->path(2,13,6,13,10,4,14,20,18,11,22,11)
            4->{path(2,7,9,7);path(15,7,22,7);path(2,17,13,17);path(19,17,22,17);drawCircle(tint,3*u,Offset(12*u,7*u),style=s);drawCircle(tint,3*u,Offset(16*u,17*u),style=s)}
        }
    }
}
@Composable fun Root(){
    val vm=Current.current
    val tab=vm.tab
    val titles=listOf(t("Главная","Home"),t("Управление","Control"),t("Файлы","Files"),t("Мониторинг","Monitor"),t("Настройки","Settings"))
    val full=vm.fullscreen&&tab==1
    val snackbar=remember{SnackbarHostState()}
    LaunchedEffect(vm.notice){if(vm.notice.isNotBlank()){val n=vm.notice;snackbar.showSnackbar(n);if(vm.notice==n)vm.notice=""}}
    BackHandler(tab!=0){
        if(full)vm.fullscreen=false
        else if(tab==2&&vm.transfer.folder!="")vm.transfer.list(vm.transfer.folder.substringBeforeLast('/',""))
        else vm.tab=0
    }
    Surface(Modifier.fillMaxSize(),color=colors.background){
        Column(Modifier.then(if(full)Modifier else Modifier.safeDrawingPadding()).imePadding()){
            if(!full)Row(Modifier.fillMaxWidth().padding(horizontal=18.dp,vertical=10.dp),verticalAlignment=Alignment.CenterVertically){
                Image(painterResource(R.drawable.ordex),null,Modifier.size(34.dp).clip(RoundedCornerShape(6.dp)))
                Spacer(Modifier.width(10.dp))
                Text("ORDEX",fontSize=20.sp,fontWeight=FontWeight.Bold,letterSpacing=1.7.sp)
                Spacer(Modifier.weight(1f))
                Text(if(vm.connected)vm.pc?.name.orEmpty() else "NEXUS   /   1.0",color=if(vm.connected)colors.primary else colors.onSurfaceVariant,fontSize=11.sp,letterSpacing=1.sp,maxLines=1)
            }
            Box(Modifier.weight(1f)){
                if(tab in 1..3&&!vm.connected)Page{Heading(titles[tab]);Panel{Note(t("Сначала подключи компьютер по локальной сети.","Connect a computer on your local network first."));Act(t("К подключению","Connect"),true){vm.tab=0}}}
                else when(tab){0->Home();1->Remote();2->FilesPage();3->Monitoring();4->Settings()}
                SnackbarHost(snackbar,Modifier.align(Alignment.BottomCenter))
            }
            if(!full)Row(Modifier.background(colors.surface).fillMaxWidth().height(68.dp)){
                titles.forEachIndexed{i,title->
                    val tint=if(tab==i)colors.primary else colors.onSurfaceVariant
                    Column(Modifier.weight(1f).fillMaxHeight().clickable{vm.tab=i},horizontalAlignment=Alignment.CenterHorizontally,verticalArrangement=Arrangement.Center){
                        NavMark(i,tint);Spacer(Modifier.height(6.dp));Text(title,color=tint,fontSize=10.sp,lineHeight=12.sp,maxLines=1,letterSpacing=(-.2).sp)
                    }
                }
            }
        }
    }
}
@Composable fun NetworkArt(){
    Canvas(Modifier.fillMaxWidth().height(124.dp)){
        val u=minOf(size.width/300,size.height/124)
        val x=(size.width-300*u)/2
        fun p(a:Int,b:Int)=Offset(x+a*u,b*u)
        val edge=Color(0xff8eabff)
        for(i in 0..28)for(j in 1..11)drawCircle(Color.White.copy(alpha=.13f),.7f*u,p(10+i*10,j*10))
        drawRoundRect(Color(0xff0c1020),p(45,17),Size(148*u,84*u),CornerRadius(6*u))
        drawRoundRect(edge,p(45,17),Size(148*u,84*u),CornerRadius(6*u),Stroke(1.6f*u))
        drawRect(Color(0xff18274f),p(51,23),Size(136*u,72*u))
        drawLine(edge,p(119,101),p(119,112),2*u)
        drawLine(edge,p(99,112),p(139,112),2*u)
        for(i in 0..3)drawLine(Color(0xff426aff).copy(alpha=1-i*.15f),p(80+i*11,80),p(120+i*11,40),6*u)
        drawRoundRect(Color(0xff101421),p(213,34),Size(43*u,81*u),CornerRadius(6*u))
        drawRoundRect(edge,p(213,34),Size(43*u,81*u),CornerRadius(6*u),Stroke(1.6f*u))
        drawLine(edge,p(229,109),p(240,109),1.6f*u)
        drawLine(Color(0xff547cff),p(169,73),p(234,73),2*u)
        listOf(169,234).forEach{drawCircle(Blue,6*u,p(it,73));drawCircle(Color.White,2*u,p(it,73))}
    }
}
@Composable fun Home(){
    val vm=Current.current
    val computers by vm.computers.collectAsState()
    val recent by vm.recent.collectAsState()
    val scan=rememberLauncherForActivityResult(ScanContract()){result->result.contents?.let(vm::pair)}
    var manual by remember{mutableStateOf(false)}
    Page{
        if(!vm.connected){
            if(vm.connecting){
                Panel{Heading(vm.pc?.name?:t("Сопряжение","Pairing"));LinearProgressIndicator(Modifier.fillMaxWidth());Note(t("Подтверди запрос в ORDEX Desktop","Check ORDEX Desktop for an approval request"));Act(t("Отмена","Cancel")){vm.disconnect()}}
            }else{
                Column(Modifier.fillMaxWidth().background(Brush.linearGradient(listOf(Color(0xff1a2447),Color(0xff10121b))),Shape).padding(17.dp),verticalArrangement=Arrangement.spacedBy(11.dp)){
                    CompositionLocalProvider(LocalContentColor provides Color.White){
                        NetworkArt()
                        Heading(t("Подключи компьютер","Connect your PC"))
                        Text(t("Открой «Удалённый доступ» в ORDEX Desktop и покажи QR-код.","Open Remote access in ORDEX Desktop and display a QR code."),fontSize=14.sp,lineHeight=20.sp,color=Color(0xffc3cbe3))
                        val prompt=t("Наведи камеру на QR-код ORDEX","Scan the ORDEX QR code")
                        Act(t("Сканировать QR-код","Scan QR code"),true,Modifier.fillMaxWidth()){
                            scan.launch(ScanOptions().setDesiredBarcodeFormats(ScanOptions.QR_CODE).setBeepEnabled(false).setOrientationLocked(false).setPrompt(prompt))
                        }
                    }
                }
                if(computers.isNotEmpty()){
                    Caption(t("Мои компьютеры","My computers"))
                    computers.forEach{p->Panel{Text(p.name);Note(p.ip+"   ·   "+DateFormat.getDateTimeInstance(3,3).format(Date(p.last)))
                        Strip{Act(t("Подключить","Connect"),true){vm.connect(if(vm.address.isBlank())p else p.copy(ip=vm.address.trim()))}
                            if(p.mac.length==12)Act("Wake-on-LAN"){vm.wakePc(p)}}}}
                }
                Row(verticalAlignment=Alignment.CenterVertically){
                    Caption(t("В локальной сети","Local network"));Spacer(Modifier.weight(1f));TextButton({vm.scan()}){Text(t("Обновить","Refresh"))}
                }
                if(vm.nearby.isEmpty())Note(t("Компьютеров пока нет. Проверь, что оба устройства в одной сети.","No computers found yet. Check that both devices are on the same network."))
                vm.nearby.forEach{(ip,name)->Act("$name    /    $ip",vm.address==ip,Modifier.fillMaxWidth()){vm.address=if(vm.address==ip)"" else ip}}
                if(manual||vm.address!="")OutlinedTextField(vm.address,{vm.address=it},label={Text(t("IPv4 компьютера","PC IPv4"))},keyboardOptions=KeyboardOptions(keyboardType=KeyboardType.Decimal),singleLine=true)
                else TextButton({manual=true}){Text(t("Ввести IP вручную","Enter IP manually"))}
            }
        }else{
            Heading(vm.pc!!.name)
            Note(vm.pc!!.ip+"     /     "+(if(vm.latency<0)"—" else vm.latency.toString()+" ms"))
            if(vm.has(1))VideoPanel(true,false,Modifier.fillMaxWidth().aspectRatio(16f/9).clip(Shape))
            if(vm.has(1)||vm.has(2))Act(t("Управлять компьютером","Control computer"),true,Modifier.fillMaxWidth()){vm.tab=1}
            if(vm.has(32))Actions()
            if(vm.has(1)&&!vm.has(2))Note(t("Включён только просмотр экрана. Для управления разреши «Ввод» на ПК в разделе «Устройства».","Screen is view only. Enable Input under Devices on the PC to control it."))
            Panel{
                Caption(t("Рабочий стол","Desktop"))
                val st=vm.stats
                if(st.has("mode"))Note((if(st.optBoolean("paused"))t("Пауза","Paused")else listOf(t("Вручную","Manual"),t("Автоматически","Automatic"),t("Расписание","Schedule"))[st.optInt("mode")])+"   /   "+t("Перемещено ","Moved ")+st.optInt("moved"))
                st.optJSONObject("pc")?.let{Note("CPU  "+number(it,"cpu")+"%     RAM  "+number(it,"usedGB")+" GiB")}
            }
            recent.filter{!it.favorite&&it.pc==vm.pc?.pin}.take(3).forEach{Note(it.label)}
            Act(t("Отключиться","Disconnect")){vm.disconnect()}
        }
    }
}
