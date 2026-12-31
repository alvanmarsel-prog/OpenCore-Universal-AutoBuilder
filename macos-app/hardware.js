// Stateless collector logic. Keep serials, EDID, UUIDs and raw logs out of reports.
function inspect(sp, ports, power) {
  var defaultDigital=false;
  var facts=[], lines=[], map=[], online=0, hdmi=0, dp=0, digital=0, buses=0, links=0;
  function clean(s){return String(s || '?').replace(/[\x00-\x1f]/g,' ').slice(0,100);}
  function fact(kind,key,value){facts.push([kind,clean(key),clean(value)].join('\t'));}
  function walk(items,visit) {
    (items||[]).forEach(function(x){visit(x);walk(x._items,visit);});
  }
  (sp.SPDisplaysDataType||[]).forEach(function(g){
    var id=String(g['spdisplays_device-id']||'').toLowerCase();
    if(!/^0x[0-9a-f]{4}$/.test(id)||id==='0xffff'||id==='0x0000') id='PCI sin confirmar';
    fact('GPU',g._name,id+' '+(g.spdisplays_mtlgpufamilysupport||'Metal sin confirmar'));
    (g.spdisplays_ndrvs||[]).forEach(function(d){
      var t=d.spdisplays_connection_type||'desconocida';
      fact('Pantalla',d._name,[t,d._spdisplays_pixels,d.spdisplays_online].join(' '));
      if(/internal|built.in/i.test(t)||/off|no$/i.test(d.spdisplays_online||''))return;
      online++;
      if(/hdmi/i.test(t))hdmi++;
      if(/displayport|display_port|usb.c|thunderbolt/i.test(t))dp++;
    });
  });
  walk(sp.SPAudioDataType,function(a){
    if(!Number(a.coreaudio_device_output))return;
    var t=a.coreaudio_device_transport||'';
    fact('Audio',a._name,t+' canales='+a.coreaudio_device_output+' predeterminado='+(a.coreaudio_default_audio_output_device||'no'));
    if(/hdmi|displayport|display_port/i.test(t+' '+a._name)){
      digital++;
      if(/yes|true|^1$/i.test(a.coreaudio_default_audio_output_device||''))defaultDigital=true;
    }
  });
  lines.push('Pantallas externas candidatas '+online+' · HDMI '+hdmi+' · DP/USB-C/TB '+dp+'. El transporte no identifica el conector físico.');
  lines.push('Salidas HDMI/DP '+digital+(hdmi&&!digital?' · Revisar audio del monitor y controlador.':' · Reproducción sin confirmar.'));
  if(digital)lines.push(defaultDigital?'Salida digital predeterminada detectada.':'La salida digital no es la predeterminada.');
  (sp.SPThunderboltDataType||[]).forEach(function(b){
    buses++;
    fact('Bus',b._name,b.device_name_key);
    Object.keys(b).filter(function(k){return /^receptacle_.*_tag$/.test(k);}).forEach(function(k){
      var r=b[k], state=r.receptacle_status_key;
      fact('TB',b._name+'/'+k,[state,r.link_status_key,r.current_speed_key].join(' '));
      if(state && /connected$/.test(state)&& !/no_devices|disconnected/.test(state))links++;
    });
    walk(b._items,function(x){fact('Dispositivo TB',b._name,x.device_name_key||x._name);});
  });
  lines.push('Thunderbolt/USB4 · buses '+buses+' · enlaces identificados '+links+'. Confirmar cambios conectando y desconectando.');
  walk(sp.SPUSBDataType,function(x){
    if(x.location_id)fact('USB',x.location_id.split(' ')[0], [x.vendor_id,x.product_id,x.device_speed].join(' '));
    else if(x.host_controller)fact('Controlador USB',x.pci_device,x.host_controller);
  });
  var groups={};
  ports.split(/^\+-o /m).slice(1).forEach(function(block){
    var slot=block.match(/^([^@\n]+)@([a-fA-F0-9]+)\s+<class (\w+)/);
    if(!slot || !/Port/.test(slot[3]))return;
    var header=block.split(/\n\s+\+-o/)[0], connector=header.match(/"UsbConnector" = (\d+)/);
    var reg=header.match(/"port" = <([a-fA-F0-9]{8})>/);
    var address=slot[2], bus=address.slice(0,2), attached=/\n\s+\+-o .*<class .*USB.*Device/.test(block);
    var row=[bus,clean(slot[1]),address,slot[3],reg?reg[1]:'?',connector?connector[1]:'?',attached?'1':'0'];
    if(reg && connector && /XHCIPort/.test(slot[3]))groups[bus]=(groups[bus]||0)+1;
    map.push(row.join('\t'));fact('Puerto',address,row.slice(1).join(' '));
  });
  lines.push('USB · '+map.length+' puertos visibles. '+(map.length?'Mapa provisional por ubicación.':'Sin mapa verificable.'));
  Object.keys(groups).forEach(function(b){if(groups[b]>15)lines.push('Revisar grupo USB '+b+' con '+groups[b]+' puertos.');});
  var sleeps=0,wakes=0,fail=0,slow=0,pairs=0,asleep=false,drivers={};
  power.split('\n').forEach(function(l){
    if(/\sSleep\s+Entering Sleep/i.test(l)){sleeps++;asleep=true;}
    if(/\sWake\s+Wake from/i.test(l)){wakes++;if(asleep)pairs++;asleep=false;}
    if(/failure during (wake|sleep)|sleep wake failure/i.test(l)){
      fail++;
      var code=l.match(/0x[a-f0-9]+/i);
      lines.push('Fallo de energía '+l.slice(0,19)+' '+(code?code[0]:''));
    }
    if(/Delays to (Sleep|Wake) notifications/.test(l)){
      slow++;
      var rx=/\[([a-zA-Z0-9_.-]+) [^\]]*?\((\d+) ms\)/g,m;
      while((m=rx.exec(l)))drivers[m[1]]=Math.max(drivers[m[1]]||0,Number(m[2]));
    }
  });
  lines.push('Energía · suspensión '+sleeps+' · reactivación '+wakes+' · pares '+pairs+' · fallos explícitos '+fail+' · avisos de demora '+slow+'.');
  Object.keys(drivers).forEach(function(d){if(drivers[d]>=1000)lines.push('Demora máxima observada '+d+' '+drivers[d]+' ms');});
  return {facts:facts.sort(),map:map.sort(),summary:lines};
}
function changes(before,after) {
  var delta=[];
  function missing(a,b,sign){
    var pool=b.slice();
    a.forEach(function(f){var i=pool.indexOf(f);if(i<0)delta.push(sign+' '+f);else pool.splice(i,1);});
  }
  missing(before,after,'−');
  missing(after,before,'+');
  return delta;
}
// Draft only. Resolve exact controller -> port relationships, never by global HSxx names.
function draft(map,tree,model){
  if(!/^[A-Za-z0-9,]+$/.test(model))return '';
  var controllers={}, addresses={}, ambiguous=false;
  tree.split(/^\+-o /m).slice(1).forEach(function(block){
    var root=block.match(/^([A-Za-z0-9_]+)@[a-f0-9]+\s+<class AppleUSBXHCIPCI/i);
    if(!root)return;
    var key=root[1];
    if(controllers[key])ambiguous=true;
    controllers[key]={};
    block.split('\n').forEach(function(line){
      var port=line.match(/^  \+-o ([A-Za-z0-9_]+)@([a-f0-9]+)\s+<class AppleUSB[0-9]+XHCIPort/i);
      if(!port)return;
      if(addresses[port[2]])ambiguous=true;
      addresses[port[2]]={controller:key,name:port[1]};
    });
  });
  map.forEach(function(row){
    var a=row.split('\t'), slot=addresses[a[2]];
    if(!slot||slot.name!==a[1]||!/^([0-9a-f]{2})000000$/i.test(a[4])||!/^\d+$/.test(a[5])){ambiguous=true;return;}
    var num=parseInt(a[4].slice(0,2),16), ports=controllers[slot.controller];
    if(!num||ports[num]||Number(a[5])>255)ambiguous=true;
    ports[num]={name:slot.name,type:Number(a[5])};
  });
  if(ambiguous||!map.length||Object.keys(addresses).length!==map.length)return '';
  function data(n){
    var alphabet='ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
    return '<data>'+alphabet[n>>2]+alphabet[(n&3)<<4]+'AAAA==</data>';
  }
  function str(k,v){return '<key>'+k+'</key><string>'+v+'</string>';}
  var xml='<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict>'+
    str('CFBundleIdentifier','local.autobuilder.usbmap.draft')+str('CFBundleName','USBMapDraft')+
    str('CFBundlePackageType','KEXT')+str('CFBundleVersion','1.0')+str('CFBundleShortVersionString','1.0')+
    str('OSBundleRequired','Root')+'<key>IOKitPersonalities</key><dict>';
  var names=Object.keys(controllers);
  if(!names.length)return '';
  for(var i=0;i<names.length;i++){
    var c=names[i], ports=controllers[c], nums=Object.keys(ports);
    if(!nums.length||nums.length>15)return '';
    xml+='<key>'+c+'</key><dict>'+str('CFBundleIdentifier','com.apple.driver.AppleUSBHostMergeProperties')+
      str('IOClass','AppleUSBHostMergeProperties')+str('IONameMatch',c)+str('IOProviderClass','AppleUSBXHCIPCI')+
      str('model',model)+'<key>IOProviderMergeProperties</key><dict><key>port-count</key>'+
      data(Math.max.apply(null,nums))+'<key>ports</key><dict>';
    var used={};
    for(var j=0;j<nums.length;j++){
      var p=ports[nums[j]];
      if(used[p.name])return '';
      used[p.name]=true;
      xml+='<key>'+p.name+'</key><dict><key>UsbConnector</key><integer>'+p.type+'</integer><key>port</key>'+data(+nums[j])+'</dict>';
    }
    xml+='</dict></dict></dict>';
  }
  return xml+'</dict></dict></plist>';
}

function run(argv){
  ObjC.import('Foundation');
  var dir=argv[0];
  function read(file){
    var s=$.NSString.stringWithContentsOfFileEncodingError($(dir+'/'+file),4,null);
    if(!s||s.isNil())throw Error('No se pudo leer '+file);
    return ObjC.unwrap(s);
  }
  function save(file,data){
    if(!$(data+'\n').writeToFileAtomicallyEncodingError($(dir+'/'+file),true,4,null))throw Error(file);
  }
  var sp=JSON.parse(read('raw.json'));
  if(!Array.isArray(sp.SPDisplaysDataType)||!sp.SPDisplaysDataType.length)throw Error('Inventario incompleto');
  var result=inspect(sp,read('ports'),read('power'));
  ['SPAudioDataType','SPThunderboltDataType','SPUSBDataType'].forEach(function(k){
    if(!Array.isArray(sp[k]))result.summary.push(k+' sin datos. Recuentos y diferencias provisionales.');
  });
  var delta=changes(read('previous').split('\n').filter(Boolean),result.facts);
  var xml=draft(result.map,read('controllers'),argv[2]);
  if(xml)save('USBMap.draft.plist',xml);
  result.summary.push(xml?'USBMap.draft.plist generado. Verificar conectores antes de usar.':'Sin borrador USB fiable. Revisar topología y límites.');
  save('devices.tsv',result.facts.join('\n'));
  save('usb.tsv',['grupo\tpuerto\tubicacion\tclase\tregistroLE\tconector\tocupado'].concat(result.map).join('\n'));
  save('diff.txt',delta.join('\n'));
  if(argv[1]!=='before')result.summary.push('Cambios '+delta.length+'\n'+delta.slice(0,15).join('\n'));
  save('summary.txt',result.summary.join('\n'));
  return result.summary.join('\n');
}
