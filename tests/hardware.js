const assert = require('assert');
const vm = require('vm');
const ctx = {};
vm.runInNewContext(require('fs').readFileSync('macos-app/hardware.js','utf8'),ctx);
const base={SPDisplaysDataType:[{'spdisplays_device-id':'0xffff'}]};
const dock={
 SPDisplaysDataType:[{spdisplays_ndrvs:[{_name:'TV',spdisplays_connection_type:'spdisplays_hdmi'},{_name:'monitor',spdisplays_connection_type:'spdisplays_displayport'}]}],
 SPAudioDataType:[{_items:[{_name:'HDMI',coreaudio_device_output:2,coreaudio_default_audio_output_device:'spaudio_yes'}]}],
 SPThunderboltDataType:[{_name:'bus',receptacle_1_tag:{receptacle_status_key:'receptacle_device_connected'},_items:[{_name:'Dock'}]}],
 SPUSBDataType:[{location_id:'0x14200000',vendor_id:'8086',product_id:'0026'}]
};
const empty=ctx.inspect(base,'',''), plug=ctx.inspect(dock,'','date Sleep Entering Sleep\ndate Wake Wake from Normal Sleep\nFailure during wake: 0x340');
assert(empty.facts[0].includes('PCI sin confirmar'));
const summary=plug.summary.join('\n');
for(const x of ['HDMI 1','DP/USB-C/TB 1','Salidas HDMI/DP 1','predeterminada detectada','enlaces identificados 1','pares 1','fallos explícitos 1'])assert(summary.includes(x),x);
assert(ctx.changes(empty.facts,plug.facts).some(x=>x.startsWith('+ Dispositivo TB')));
assert(ctx.changes(plug.facts,empty.facts).some(x=>x.startsWith('− Dispositivo TB')));
assert.equal(ctx.changes(plug.facts,plug.facts).length,0);
console.log('PASS HDMI / DP / audio / TB connect-disconnect / sleep-wake / masked PCI');
const tree='+-o XHC@14000000  <class AppleUSBXHCIPCI,\n  +-o HS01@14100000  <class AppleUSB20XHCIPort,';
const ports='+-o HS01@14100000  <class AppleUSB20XHCIPort,\n "port" = <01000000>\n "UsbConnector" = 3\n  +-o Camera@14100000  <class IOUSBHostDevice,';
const rows=ctx.inspect({},ports,'').map;
assert(rows[0].endsWith('3\t1'));
assert(ctx.draft(rows,tree,'MacBookPro16,2').includes('<data>AQAAAA==</data>'));
assert(!ctx.draft(rows,tree+ '\n'+tree,'MacBookPro16,2'));
assert(!ctx.draft(rows,tree.replace('HS01','HS02'),'MacBookPro16,2'));
assert(!ctx.draft(rows,tree,''));
let many=[], all='+-o XHC@14000000  <class AppleUSBXHCIPCI,';
for(let n=1;n<=16;n++){
 const num=n.toString(16).padStart(2,'0');
 all+='\n  +-o HS'+n+'@14'+num+'0000  <class AppleUSB20XHCIPort,';
 many.push(['14','HS'+n,'14'+num+'0000','AppleUSB20XHCIPort',num+'000000',3,0].join('\t'));
 if(n===15)assert(ctx.draft(many,all,'MacBookPro16,2'));
}
assert(!ctx.draft(many,all,'MacBookPro16,2'));
console.log('PASS USB draft, ambiguous maps and >15 ports rejected');
