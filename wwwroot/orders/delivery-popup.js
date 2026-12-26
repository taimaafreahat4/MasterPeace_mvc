(() => {
    const trigger=document.querySelector('[data-delivery-popup]');
    const dialog=document.getElementById('receipt-dialog');
    const frame=dialog?.querySelector('[data-delivery-frame]');
    if(!trigger||!dialog||!frame||typeof dialog.showModal!=='function')return;
    const syncAvailability=()=>{
        const status=document.querySelector('[data-order-status]')?.dataset.orderStatus?.toLowerCase();
        const available=status==='delivered';
        trigger.setAttribute('aria-disabled',String(!available));
        if(available) trigger.removeAttribute('tabindex');
        else trigger.setAttribute('tabindex','-1');
    };
    syncAvailability();
    document.addEventListener('orderTrackingUpdated',syncAvailability);
    trigger.addEventListener('click',event=>{
        event.preventDefault();
        if(trigger.getAttribute('aria-disabled')==='true')return;
        frame.src=trigger.dataset.popupUrl;
        dialog.showModal();
        dialog.querySelector('[data-close-delivery]').focus();
    });
    dialog.querySelector('[data-close-delivery]').addEventListener('click',()=>dialog.close());
    dialog.addEventListener('click',event=>{if(event.target===dialog)dialog.close();});
    dialog.addEventListener('close',()=>{
        frame.removeAttribute('src');
        trigger.focus();
    });
})();
