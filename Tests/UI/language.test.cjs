const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../PreviewAssets/components/language.js'), 'utf8');
function page({cookie = '', saved = null, blocked = false, lang = 'en'} = {}) {
    const listeners = {}, directions = [{dir:'ltr'}];
    const element = (tag, attrs = {}) => ({ nodeType:1, tag, attrs, childNodes:[],
        classList:{toggle(){}}, dataset:{},
        matches(selector){ return selector.split(',').some(s => s === tag || (tag === 'option' && s === 'option:not([value])' && !('value' in attrs))); },
        closest(){return null;}, getAttribute(k){return this.attrs[k] ?? null;},
        setAttribute(k,v){this.attrs[k]=v;},hasAttribute(k){return k in this.attrs;} });
    const body = element('body');
    const doc = { readyState:'loading', documentElement:{lang,dir:'ltr'}, body,
        get cookie(){return cookie;},set cookie(v){cookie=v.split(';')[0];},
        addEventListener(){}, querySelector(){return null;},
        querySelectorAll(s){return s === '[data-language-direction]' ? directions : [];},
        createTreeWalker(root){let index=0;return {nextNode(){this.currentNode=root.childNodes[index++];return Boolean(this.currentNode);}};} };
    const context = {window:{dispatchEvent(e){listeners[e.type]?.(e);}}, document:doc,
        location:{protocol:'http:'},CustomEvent:class{constructor(type,options){this.type=type;this.detail=options.detail;}},
        Node:{TEXT_NODE:3,ELEMENT_NODE:1},NodeFilter:{SHOW_ELEMENT:1,SHOW_TEXT:4,FILTER_REJECT:2,FILTER_ACCEPT:1},
        localStorage:{getItem(){if(blocked)throw Error('disabled');return saved;},setItem(k,v){if(blocked)throw Error('disabled');saved=v;}} };
    vm.runInNewContext(source.replace('    if (document.readyState === "loading")', '    window.testing = { translateNode, localize };\n    if (document.readyState === "loading")'),context);
    const text = (value,tag='span') => {const parent=element(tag);const node={nodeType:3,nodeValue:value,parentElement:parent};body.childNodes.push(node);return {node,parent};};
    return {ui:context.window.stockMindLanguage,testing:context.window.testing,doc,directions,text,element};
}
test('language falls back to the server cookie when storage is blocked or invalid',()=>{
    assert.equal(page({cookie:'other=1; stockMindLanguage=ar',blocked:true}).ui.get(),'ar');
    assert.equal(page({cookie:'stockMindLanguage=ar',saved:'invalid'}).ui.get(),'ar');
    assert.equal(page({cookie:'stockMindLanguage=ar',saved:'en'}).ui.get(),'en');
});
test('switching language works with blocked storage, updates nested RTL and survives cookie reload',()=>{
    const p=page({cookie:'stockMindLanguage=ar',blocked:true});
    p.ui.set('ar'); assert.equal(p.doc.documentElement.dir,'rtl');assert.equal(p.directions[0].dir,'rtl');
    p.ui.set('en'); assert.equal(p.ui.get(),'en');assert.equal(p.directions[0].dir,'ltr');
    assert.equal(page({cookie:p.doc.cookie,blocked:true}).ui.get(),'en');
});
test('new UI labels and month names round-trip through Arabic without accumulating translations',()=>{
    const p=page(); const title=p.text('Store overview').node;const month=p.text('Jul').node;
    for(let i=0;i<3;i++){p.ui.set('ar');assert.equal(title.nodeValue,'نظرة عامة على المتجر');assert.equal(month.nodeValue,'يوليو');p.ui.set('en');assert.equal(title.nodeValue,'Store overview');assert.equal(month.nodeValue,'Jul');}
});
test('server-rendered Arabic labels switch back to English',()=>{
    const p=page({cookie:'stockMindLanguage=ar'});const n=p.text('نظرة عامة على المتجر').node;
    p.ui.set('en');assert.equal(n.nodeValue,'Store overview');p.ui.set('ar');assert.equal(n.nodeValue,'نظرة عامة على المتجر');
});
test('live content is treated as a new source after a notification changes',()=>{
    const p=page();const n=p.text('Monthly sales').node;p.ui.set('ar');n.nodeValue='Recent products';
    p.testing.translateNode(n,'ar');assert.equal(n.nodeValue,'أحدث المنتجات');p.ui.set('en');assert.equal(n.nodeValue,'Recent products');
});
test('translating labels preserves submitted option values and entered form data',()=>{
    const p=page();const {node,parent}=p.text('Monthly payouts','option');
    Object.defineProperty(parent,'value',{configurable:true,get(){return this.fixed ?? node.nodeValue;},set(v){this.fixed=v;}});
    p.ui.set('ar');assert.equal(parent.value,'Monthly payouts');assert.notEqual(node.nodeValue,'Monthly payouts');
    const input=p.element('input',{name:'email',value:'someone@example.com',placeholder:'Business name'});
    p.testing.translateNode(input,'ar');assert.equal(input.attrs.value,'someone@example.com');assert.equal(input.attrs.placeholder,'اسم المنشأة');
});

test('legacy bilingual labels render only the selected language',()=>{
    const p=page();const n=p.text('Bundles · الحزم').node;p.ui.set('en');assert.equal(n.nodeValue,'Bundles');p.ui.set('ar');assert.equal(n.nodeValue,'الحزم');p.ui.set('en');assert.equal(n.nodeValue,'Bundles');
});
