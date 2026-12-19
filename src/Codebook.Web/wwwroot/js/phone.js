(() => {
    const menu=document.getElementById('app-menu');
    const trigger=menu?.querySelector('.menu-trigger');
    if(!trigger) return;
    menu.classList.add('collapsible');
    function expand(open){
        trigger.setAttribute('aria-expanded',String(open));
        menu.classList.toggle('expanded',open);
        trigger.textContent=open?'× Chiudi':'☰ Menu';
    }
    trigger.addEventListener('click',()=>expand(!menu.classList.contains('expanded')));
    document.addEventListener('keydown',e=>{
        if(e.key==='Escape' && menu.classList.contains('expanded')){ expand(false); trigger.focus(); }
    });
    document.addEventListener('click',e=>{if(!menu.contains(e.target)) expand(false);});
    window.addEventListener('pageshow',()=>expand(false));
})();
