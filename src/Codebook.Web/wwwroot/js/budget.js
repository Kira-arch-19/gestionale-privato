(() => {
    const form=document.querySelector('#allocation-form');
    if(!form) return;
    const list=form.querySelector('#allocations');
    const template=list.firstElementChild.cloneNode(true);
    const output=form.querySelector('#unassigned');
    const euro=new Intl.NumberFormat('it-IT',{style:'currency',currency:'EUR'});
    function cents(value) {
        const input=value.trim().replace(',','.');
        if(input==='') return 0;
        return /^\d+(\.\d{0,2})?$/.test(input)?Math.round(Number(input)*100):NaN;
    }
    function refresh(){
        let rest=cents(form.elements.total.value);
        list.querySelectorAll('[name=allocation]').forEach(x=>rest-=cents(x.value));
        output.classList.toggle('over',rest<0 || !Number.isFinite(rest));
        output.textContent=Number.isFinite(rest)?(rest<0?'Oltre il limite · ':'Da assegnare · ')+euro.format(Math.abs(rest)/100):'Controlla gli importi.';
    }
    form.querySelector('#add-allocation').addEventListener('click',()=>{
        const line=template.cloneNode(true);
        line.querySelectorAll('input').forEach(x=>x.value='');
        list.append(line);
        line.querySelector('input').focus();
    });
    list.addEventListener('click',e=>{
        if(e.target.matches('button')){e.target.closest('.alloc-line').remove(); refresh();}
    });
    form.addEventListener('input',refresh);
    refresh();
})();
