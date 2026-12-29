const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const code=fs.readFileSync(require('node:path').join(__dirname,'../../wwwroot/admin/components/admin-notifications.js'),'utf8');

function harness(summaries,inbox=[]) {
    const calls=[],toasts=[],listeners={};
    const badge={hidden:false,textContent:''};
    const sections=['all','orders','products'].map(section=>({dataset:{adminSectionCount:section},hidden:false,textContent:''}));
    const bell={dataset:{countUrl:'/Profile/AdminNotificationSummary'},querySelector:()=>badge,setAttribute(){}};
    const document={
        visibilityState:'visible',
        querySelector(selector){
            if(selector==='[data-admin-notification-bell]')return bell;
            if(selector.includes('__RequestVerificationToken'))return {value:'csrf-test'};
            return null;
        },
        querySelectorAll:()=>sections,
        addEventListener:(name,fn)=>listeners[name]=fn,
        createElement(tag){return {tag,dataset:{},children:[],setAttribute(){},append(...items){this.children.push(...items);},addEventListener(){},remove(){}};},
        body:{append:node=>toasts.push(node)}
    };
    let poll;
    const navigations=[];
    const window={setInterval:fn=>poll=fn,setTimeout(){},location:{assign:href=>navigations.push(href)}};
    const fetch=async (url,options={})=>{
        calls.push({url,options});
        return {ok:true,redirected:false,json:async ()=>url.includes('AdminNotificationSummary')?summaries.shift():{items:inbox}};
    };
    vm.runInNewContext(code,{document,window,fetch,URLSearchParams,BigInt});
    const flush=()=>new Promise(resolve=>setImmediate(resolve));
    return {calls,toasts,badge,sections,listeners,navigations,flush,poll:async()=>{await poll();await flush();}};
}

test('sidebar shows unread counts and hides empty categories without toasting old events',async()=>{
    const h=harness([{unread:2,sections:{all:2,orders:2},newestId:'40'}]);
    await h.flush();
    assert.equal(h.badge.textContent,'2');
    assert.equal(h.sections[1].textContent,'2');
    assert.equal(h.sections[2].hidden,true);
    assert.equal(h.toasts.length,0);
});

test('a new event is announced even if reading an older one leaves the total unchanged',async()=>{
    const h=harness([
        {unread:2,sections:{orders:2,all:2},newestId:'40'},
        {unread:2,sections:{orders:1,products:1,all:2},newestId:'41'},
        {unread:1,sections:{orders:1,all:1},newestId:'40'}
    ],[{id:41,title:'Product updated',message:'Seller',href:'/Admin/Products'}]);
    await h.flush();
    await h.poll();
    assert.equal(h.toasts.length,1);
    assert.equal(h.sections[2].textContent,'1');
    await h.poll();
    assert.equal(h.toasts.length,1);
    assert.equal(h.sections[2].hidden,true);
});

test('sidebar navigation marks only its category read, with CSRF protection',async()=>{
    const h=harness([{unread:2,sections:{orders:2},newestId:'40'}]);
    await h.flush();
    let prevented=false;
    const link={dataset:{adminNotificationSection:'orders'},href:'/Orders/AdminList'};
    await h.listeners.click({button:0,target:{closest:()=>link},preventDefault(){prevented=true;}});
    const posted=h.calls.find(c=>c.options.method==='POST');
    assert.equal(prevented,true);
    assert.equal(posted.url,'/Profile/ReadAdminSection');
    assert.equal(posted.options.body.get('section'),'orders');
    assert.equal(posted.options.body.get('__RequestVerificationToken'),'csrf-test');
    assert.deepEqual(h.navigations,['/Orders/AdminList']);
});

test('opening the notifications list preserves unread items until individually opened',async()=>{
    const h=harness([{unread:2,sections:{all:2},newestId:'40'}]);
    await h.flush();
    const link={dataset:{adminNotificationSection:'all'},href:'/Profile/Notifications'};
    await h.listeners.click({button:0,target:{closest:()=>link},preventDefault(){throw Error('must allow navigation');}});
    assert.equal(h.calls.filter(c=>c.options.method==='POST').length,0);
});

test('opening one notification marks that notification without marking all others',async()=>{
    const h=harness([{unread:2,sections:{all:2},newestId:'40'}]);
    await h.flush();
    const link={dataset:{adminNotificationRead:'40'},href:'/Orders/AdminDetails/123'};
    await h.listeners.click({button:0,target:{closest:()=>link},preventDefault(){}});
    const posted=h.calls.find(c=>c.options.method==='POST');
    assert.equal(posted.url,'/Profile/Read');
    assert.equal(posted.options.body.get('notificationId'),'40');
    assert.equal(posted.options.body.get('inbox'),'true');
});
