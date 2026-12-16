package dev.ordex

import android.content.Intent
import android.webkit.MimeTypeMap
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts.*
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.text.DateFormat
import java.util.Date

fun number(j:JSONObject,key:String)=j.optDouble(key).takeIf{it.isFinite()}?.let{"%.1f".format(it)}?:"—"
@Composable fun Actions(){
    val vm=Current.current
    var warning by remember{mutableStateOf<Pair<String,String>?>(null)}
    Panel{
        Caption(t("Быстрые действия","Quick actions"))
        Strip{
            listOf("volume-" to "−", "volume+" to "+", "mute" to t("Без звука","Mute"),"previous" to "⏮","play" to "▶ / Ⅱ","next" to "⏭").forEach{(key,title)->Act(title){vm.action(key)}}
        }
        Strip{
            listOf("lock" to t("Блокировка","Lock"),"sleep" to t("Сон","Sleep"),"restart" to t("Перезапуск","Restart"),"shutdown" to t("Выключить","Shut down")).forEach{pair->Act(pair.second){warning=pair}}
        }
        for((field,act) in listOf("programs" to "app","folders" to "folder")){
            val arr=vm.info.optJSONArray(field)
            if(arr!=null&&arr.length()>0)Strip{repeat(arr.length()){i->Act(arr.getString(i)){vm.action(act,index=i)}}}
        }
    }
    warning?.let{pair->Confirm(pair.second+"?",{warning=null}){vm.action(pair.first,true);warning=null}}
}
@Composable fun Confirm(title:String,cancel:()->Unit,accept:()->Unit){
    AlertDialog(onDismissRequest=cancel,title={Text(title)},confirmButton={TextButton(accept){Text(t("Подтвердить","Confirm"))}},
        dismissButton={TextButton(cancel){Text(t("Отмена","Cancel"))}})
}
@Composable fun Monitoring(){
    val vm=Current.current
    val pc=vm.stats.optJSONObject("pc")
    val shade=colors.primary
    var selected by remember{mutableIntStateOf(-1)}
    Page{
        Heading(t("Мониторинг","Monitoring"))
        if(!vm.has(64))Note(t("Разреши показатели в разделе «Устройства» на ПК.","Allow metrics under Devices on the PC."))
        else if(pc==null)LinearProgressIndicator(Modifier.fillMaxWidth())
        else{
            Panel{
                Caption("CPU   /   120 s")
                Heading(number(pc,"cpu")+" %")
                val samples=vm.samples.toList()
                Canvas(Modifier.fillMaxWidth().height(116.dp).clickable{if(samples.isNotEmpty())selected=if(selected<1)samples.lastIndex else selected-1}){
                    for(n in 1..4)drawLine(shade.copy(.16f),Offset(0f,size.height*n/4),Offset(size.width,size.height*n/4),2f)
                    fun point(i:Int)=Offset(i*size.width/59,size.height*(1-samples[i].toFloat()/100))
                    for(i in 1 until samples.size)drawLine(shade,point(i-1),point(i),4f,StrokeCap.Round)
                    if(selected in samples.indices)drawCircle(shade,8f,point(selected))
                }
                samples.getOrNull(selected)?.let{Note("−"+(samples.lastIndex-selected)*2+" s    %.1f %%".format(it))}
                Note(number(pc,"mHz")+" MHz   ·   "+number(pc,"cpuTemp")+" °C")
            }
            Panel{
                Text("GPU 3D    "+number(pc,"gpu")+" %    /    "+number(pc,"gpuTemp")+" °C")
                Note("VRAM    "+number(pc,"vramMB")+" MiB")
                Text("RAM    "+number(pc,"usedGB")+" / "+number(pc,"totalGB")+" GiB")
                Note("LAN    "+number(pc,"networkKB")+" KiB/s")
                Note(t("Работает ","Uptime ")+pc.optLong("uptime")/60+" min")
                pc.optJSONArray("disks")?.let{disks->repeat(disks.length()){val d=disks.getJSONObject(it);Note(d.getString("name")+"   "+number(d,"free")+" GiB "+t("свободно","free"))}}
                Note(t("—  нет данных от компьютера","—  unavailable on the host"))
            }
        }
    }
}
@Composable fun Settings(){
    val vm=Current.current
    val pcs by vm.computers.collectAsState()
    var guide by remember{mutableStateOf(false)}
    var rename by remember{mutableStateOf<Pc?>(null)}
    var group by remember{mutableStateOf("")}
    var combo by remember{mutableStateOf("")}
    val shortcuts=pref("shortcuts").lines().filter{it.contains("|")}
    Page{
        Heading(t("Настройки","Settings"))
        Panel{
            Choice(t("Язык","Language"),"lang",listOf("ru" to "Русский","en" to "English"),"ru")
            Toggle(t("Светлая тема","Light theme"),"light")
            Toggle(t("Переподключение","Reconnect"),"auto",true,"true","false")
        }
        pcs.forEach{item->
            Panel{
                Text(item.name+"    /    "+item.ip)
                Strip{
                    Act(t("Имя","Rename")){rename=item}
                    Act(t("Забыть","Forget")){if(vm.pc?.pin==item.pin)vm.disconnect();vm.forget(item)}
                }
            }
        }
        Panel{
            Caption(t("Управление","Controls"))
            Act(t("Обучение жестам","Practice gestures")){guide=true}
            Choice(t("Сторона кнопок","Control side"),"side",listOf("left" to t("Слева","Left"),"right" to t("Справа","Right")),"right")
            Choice(t("Прозрачность","Opacity"),"opacity",listOf("0.5" to "50%","0.75" to "75%","1" to "100%"),"1")
            Choice(t("Чувствительность","Sensitivity"),"sensitivity",listOf("0.8" to "0.8×","1.5" to "1.5×","2.5" to "2.5×"),"1.5")
            Toggle(t("Ускорение курсора","Acceleration"),"accel",true,"on","off")
            Toggle(t("Вибрация","Haptic feedback"),"haptic",true,"on","off")
        }
        Panel{VideoOptions()}
        Panel{
            Caption(t("Свои сочетания","Custom shortcuts"))
            OutlinedTextField(group,{group=it.take(20)},label={Text(t("Группа","Group"))},singleLine=true)
            OutlinedTextField(combo,{combo=it.take(60)},label={Text("Ctrl+Shift+S")},singleLine=true)
            Act(t("Добавить","Add"),true){
                if(group.isNotBlank()&&!group.contains('|')&&runCatching{hotkey(combo)}.isSuccess){
                    vm.save("shortcuts",(shortcuts+("$group|$combo")).distinct().joinToString("\n"));combo=""
                }else vm.notice=vm.t("Проверь группу и клавиши","Check the group and keys")
            }
            shortcuts.sorted().forEach{line->Row(verticalAlignment=Alignment.CenterVertically){
                Text(line.replace("|"," · "),Modifier.weight(1f));Act("×"){vm.save("shortcuts",(shortcuts-line).joinToString("\n"))}
            }}
        }
        Note("ORDEX  /  NEXUS EDITION    1.0.0")
    }
    if(guide)Guide{guide=false}
    rename?.let{item->Prompt(t("Имя","Name"),item.name,{rename=null}){vm.rename(item,it);rename=null}}
}
@Composable fun Prompt(title:String,initial:String,cancel:()->Unit,accept:(String)->Unit){
    var value by remember{mutableStateOf(initial)}
    AlertDialog(onDismissRequest=cancel,title={Text(title)},text={OutlinedTextField(value,{value=it},singleLine=true)},
        confirmButton={TextButton({if(value.isNotBlank()&&!value.contains('/')&&!value.contains('\\'))accept(value)}){Text("OK")}},
        dismissButton={TextButton(cancel){Text(t("Отмена","Cancel"))}})
}
@Composable fun FilesPage(){
    val vm=Current.current
    val tr=vm.transfer
    if(!vm.has(4)){Page{Note(t("Разреши файлы в разделе «Устройства» на ПК и добавь папку.","Allow files under Devices and share a folder on your PC."))};return}
    val upload=rememberLauncherForActivityResult(OpenDocument()){uri->uri?.let{runCatching{tr.upload(it)}.onFailure(vm::error)}}
    val download=rememberLauncherForActivityResult(CreateDocument("application/octet-stream")){uri->if(uri!=null)tr.pending?.let{tr.download(it,uri)}}
    var selected by remember{mutableStateOf<Node?>(null)}
    var deleting by remember{mutableStateOf<Node?>(null)}
    var edit by remember{mutableStateOf<Node?>(null)}
    var folder by remember{mutableStateOf(false)}
    var search by remember{mutableStateOf("")}
    var sort by remember{mutableIntStateOf(0)}
    val recents by vm.recent.collectAsState()
    val favorites=recents.filter{it.favorite&&it.pc==vm.pc?.pin}
    LaunchedEffect(vm.link){tr.list()}
    LaunchedEffect(tr.folder){search=""}
    LaunchedEffect(tr.preview){
        val file=tr.preview?:return@LaunchedEffect
        val uri=FileProvider.getUriForFile(vm.app,"dev.ordex.mobile.previews",file)
        val type=MimeTypeMap.getSingleton().getMimeTypeFromExtension(file.extension.lowercase())?:"application/octet-stream"
        runCatching{vm.app.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri,type)
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK))}.onFailure{vm.error(it)}
        tr.preview=null
    }
    Column(Modifier.fillMaxSize().padding(horizontal=16.dp),verticalArrangement=Arrangement.spacedBy(9.dp)){
        Strip{
            if(tr.folder!="")Act("←"){tr.list(tr.folder.substringBeforeLast('/',""))}
            Act(t("Корни","Roots")){tr.list("")}
            Act("↻"){tr.list()}
            if(vm.has(8)&&tr.folder.isNotEmpty()){
                Act(t("Загрузить","Upload"),true){upload.launch(arrayOf("*/*"))}
                Act(t("+ Папка","+ Folder")){folder=true}
                tr.selection?.let{item->Act(t("Вставить","Paste")){tr.command(if(tr.moving)"move" else "copy",item.path,tr.folder+"/"+item.name);tr.selection=null}}
            }
        }
        if(tr.folder!="")Note(tr.folder)
        if(favorites.isNotEmpty())Strip{favorites.forEach{row->Act("★ "+row.label){tr.list(row.path)}}}
        Row(verticalAlignment=Alignment.CenterVertically){
            OutlinedTextField(search,{search=it},Modifier.weight(1f),placeholder={Text(t("Поиск в папке","Find in folder"))},singleLine=true)
            Spacer(Modifier.width(6.dp))
            Act(listOf(t("Имя","Name"),t("Размер","Size"),t("Дата","Date"))[sort]){sort=(sort+1)%3}
        }
        if(tr.progress>=0){
            Note(tr.title+"   "+(100*tr.progress).toInt()+"%")
            LinearProgressIndicator(progress={tr.progress},modifier=Modifier.fillMaxWidth());Act(t("Отмена","Cancel")){tr.cancel()}
        }else tr.retry?.let{resume->Act(t("Продолжить","Resume")+"   "+tr.title){resume()}}
        val nodes=remember(tr.entries,search,sort){tr.entries.filter{it.name.contains(search,true)}.sortedWith(
            compareByDescending<Node>{it.dir}.then(when(sort){1->compareByDescending{it.size};2->compareByDescending{it.time};else->compareBy{it.name.lowercase()}}))}
        LazyColumn(Modifier.weight(1f)){
            items(nodes,key={it.path}){item->
                Row(Modifier.fillMaxWidth().clickable{if(item.dir)tr.list(item.path)else selected=item}.padding(vertical=11.dp),verticalAlignment=Alignment.CenterVertically){
                    if(item.dir)NavMark(2,colors.primary)else Caption(item.name.substringAfterLast('.',"·").take(4))
                    Spacer(Modifier.width(12.dp))
                    Column(Modifier.weight(1f)){
                        Text(item.name,maxLines=2,overflow=TextOverflow.Ellipsis)
                        if(item.time>0)Note((if(!item.dir)"%.1f MiB   ".format(item.size/1048576.0)else "")+DateFormat.getDateTimeInstance(3,3).format(Date(item.time)))
                    }
                    TextButton({selected=item}){Text("•••")}
                }
                HorizontalDivider(color=colors.outline.copy(.45f))
            }
            if(nodes.isEmpty())item{Note(t("Нет доступных элементов","No available items"))}
        }
    }
    selected?.let{item->AlertDialog(onDismissRequest={selected=null},title={Text(item.name)},text={
        Column(Modifier.verticalScroll(rememberScrollState())){
            if(item.dir)Act(if(favorites.any{it.path==item.path})t("Из избранного","Unfavorite")else t("В избранное","Favorite")){
                tr.remember(item.path,item.name,true);selected=null
            } else{
                Act(t("Открыть в приложении","Open with viewer")){tr.download(item);selected=null}
                Act(t("Скачать","Download"),true){tr.pending=item;download.launch(item.name);selected=null}
            }
            if(vm.has(8)&&item.path.contains('/')){
                Act(t("Переименовать","Rename")){edit=item;selected=null}
                if(!item.dir)Act(t("Копировать","Copy")){tr.selection=item;tr.moving=false;selected=null}
                Act(t("Переместить","Move")){tr.selection=item;tr.moving=true;selected=null}
                if(vm.has(16))Act(t("Удалить","Delete")){deleting=item;selected=null}
            }
        }},confirmButton={TextButton({selected=null}){Text(t("Закрыть","Close"))}})}
    deleting?.let{item->Confirm(t("Удалить ","Delete ")+item.name+"?",{deleting=null}){tr.command("delete",item.path);deleting=null}}
    edit?.let{item->Prompt(t("Имя","Name"),item.name,{edit=null}){tr.command("move",item.path,tr.folder+"/"+it);edit=null}}
    if(folder)Prompt(t("Создать папку","New folder"),"",{folder=false}){tr.command("mkdir",tr.folder+"/"+it);folder=false}
}
