(() => {
    const form=document.querySelector('[data-delivery-sign]');
    if(form && window.SignaturePad){
        const canvas=form.querySelector('canvas');
        const pad=new SignaturePad(canvas,{backgroundColor:'rgb(255,255,255)',penColor:'#071735'});
        form.querySelector('[data-signature-clear]').addEventListener('click',()=>pad.clear());
        form.querySelector('[data-signature-undo]').addEventListener('click',()=>{const points=pad.toData();points.pop();pad.fromData(points);});
        form.addEventListener('submit',event=>{
            const error=form.querySelector('[data-signature-error]');
            if(pad.isEmpty()){event.preventDefault();error.hidden=false;canvas.focus();return;}
            error.hidden=true;form.elements.signatureImage.value=pad.toDataURL('image/png');
            form.querySelector('button[type=submit]').disabled=true;
        });
    }
    const send=document.querySelector('[data-otp-send]');
    if(send){
        const button=send.querySelector('button'),label=button.textContent,until=Date.parse(send.dataset.resendAt);
        const tick=()=>{const seconds=Math.max(0,Math.ceil((until-Date.now())/1000));button.disabled=seconds>0;button.textContent=seconds>0?label+' ('+seconds+'s)':label;};
        if(Number.isFinite(until)){tick();const timer=setInterval(()=>{tick();if(Date.now()>=until)clearInterval(timer);},1000);}
        send.addEventListener('submit',()=>{button.disabled=true;});
    }
    const expiry=document.querySelector('[data-otp-countdown]');
    if(expiry&&expiry.dataset.expires){
        const until=Date.parse(expiry.dataset.expires),ar=document.querySelector('.delivery-page')?.dir==='rtl';
        const timer=setInterval(()=>{const seconds=Math.max(0,Math.ceil((until-Date.now())/1000));
            expiry.textContent=(ar?'صلاحية الرمز المتبقية':'Code expires in')+' '+Math.floor(seconds/60)+':'+String(seconds%60).padStart(2,'0');
            if(seconds===0)clearInterval(timer);
        },1000);
    }
})();
