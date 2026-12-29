const {test}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path'),vm=require('node:vm');
const source=fs.readFileSync(path.join(__dirname,'../../PreviewAssets/components/theme.js'),'utf8');
function page({saved=null,cookie='',blocked=false,systemDark=false}={}){
 const events={},root={dataset:{},style:{},lang:'ar'};
 const document={readyState:'loading',documentElement:root,querySelectorAll(){return [];},addEventListener(){},get cookie(){return cookie;},set cookie(v){cookie=v.split(';')[0];}};
 const context={document,location:{protocol:'http:'},window:{matchMedia(){return {matches:systemDark,addEventListener(k,fn){events.media=fn;}};},addEventListener(k,fn){events[k]=fn;}},localStorage:{getItem(){if(blocked)throw Error();return saved;},setItem(k,v){if(blocked)throw Error();saved=v;}}};
 vm.runInNewContext(source,context);return {ui:context.window.stockMindTheme,document,root,events};
}
test('dark preference and color scheme apply before controls are mounted',()=>{const p=page({saved:'dark'});assert.equal(p.root.dataset.theme,'dark');assert.equal(p.root.style.colorScheme,'dark');});
test('theme follows the cookie when local storage is blocked',()=>{const p=page({blocked:true,cookie:'stockMindTheme=dark'});assert.equal(p.root.dataset.theme,'dark');p.ui.set('light');assert.equal(p.root.dataset.theme,'light');assert.equal(page({blocked:true,cookie:p.document.cookie}).root.dataset.theme,'light');});
test('system preference and explicit theme choices work across storage events',()=>{const p=page({systemDark:true});assert.equal(p.root.dataset.theme,'dark');p.events.storage({key:'stockMindTheme',newValue:'light'});assert.equal(p.root.dataset.theme,'light');p.ui.set('dark');assert.equal(p.ui.get(),'dark');});
