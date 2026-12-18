(() => {
    const trigger=document.querySelector('[data-delivery-popup]');
    const dialog=document.getElementById('receipt-dialog');
    const frame=dialog?.querySelector('[data-delivery-frame]');
    if(!trigger||!dialog||!frame||typeof dialog.showModal!=='function')return;
    trigger.addEventListener('click',event=>{
        event.preventDefault();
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
