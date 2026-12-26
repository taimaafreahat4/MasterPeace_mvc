document.addEventListener('DOMContentLoaded',()=>{
  const form=document.getElementById('forecast-filters');
  if(form){form.querySelectorAll('select,input[type=radio]').forEach(input=>input.addEventListener('change',()=>form.requestSubmit()));}
  const toggle=document.getElementById('forecast-chart-toggle');
  if(toggle){toggle.addEventListener('click',()=>{const detail=toggle.closest('.df-next-chart').classList.toggle('is-detailed');toggle.setAttribute('aria-pressed',String(detail));});}
  const number=document.querySelector('.df-next-number strong[data-count]');
  if(number && !matchMedia('(prefers-reduced-motion: reduce)').matches){const target=Number(number.dataset.count);if(Number.isFinite(target)&&target>0){const start=performance.now();const animate=now=>{const progress=Math.min(1,(now-start)/700);number.textContent=new Intl.NumberFormat('en-US').format(Math.round(target*(1-(1-progress)**3)));if(progress<1)requestAnimationFrame(animate);};requestAnimationFrame(animate);}}
});
