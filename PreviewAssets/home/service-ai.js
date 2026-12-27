(() => {
    'use strict';
    const root = document.querySelector('.ai-page');
    if (!root) return;
    const labels = Array.from(root.querySelectorAll('[data-ai-ar]'), element => ({ element, en:element.textContent, ar:element.dataset.aiAr }));
    const tabs = Array.from(root.querySelectorAll('[role="tab"]'));
    const inputs = ['ai-quantity','ai-cost','ai-price'].map(id => document.getElementById(id));
    const values = [24,26,23,29,31,28,32,35,30,27,25,29];
    const now = new Date();
    const dates = values.map((_, i) => new Date(now.getFullYear(),now.getMonth()+i+1,1));
    let language = 'en', month = 0, plan = 'bundle', prompt = 'analysis';
    const text = (en, ar) => language === 'ar' ? ar : en;
    const number = value => new Intl.NumberFormat(language === 'ar' ? 'ar-JO' : 'en', { maximumFractionDigits:2 }).format(value);
    const money = value => text('JOD ', 'د.أ ') + number(value);
    const setText = (id, content) => { document.getElementById(id).textContent = content; };

    function selectService(tab) {
        for (const item of tabs) {
            const active = item === tab;
            item.setAttribute('aria-selected', String(active));
            item.tabIndex = active ? 0 : -1;
            document.getElementById(item.getAttribute('aria-controls')).hidden = !active;
        }
    }
    tabs.forEach((tab,index) => {
        tab.addEventListener('click', () => selectService(tab));
        tab.addEventListener('keydown', event => {
            let next;
            const rtl = document.documentElement.dir === 'rtl';
            if (event.key === 'ArrowRight') next = (index + (rtl ? -1 : 1) + tabs.length) % tabs.length;
            if (event.key === 'ArrowLeft') next = (index + (rtl ? 1 : -1) + tabs.length) % tabs.length;
            if (event.key === 'Home') next = 0;
            if (event.key === 'End') next = tabs.length-1;
            if (next !== undefined) { event.preventDefault(); selectService(tabs[next]); tabs[next].focus(); }
        });
    });

    function calculate() {
        const valid = inputs.every(input => input.value !== '' && input.checkValidity());
        const result = document.getElementById('ai-calc-result');
        if (!valid) {
            result.dataset.tone = 'neutral';
            for (const id of ['ai-margin','ai-order-cost','ai-profit','ai-break-even']) setText(id,'—');
            setText('ai-margin-status',text('Enter valid positive values to update the example.','أدخل قيم موجبة وصحيحة لتحديث المثال.'));
            return;
        }
        const [quantity,cost,price] = inputs.map(input => Number(input.value));
        // Demonstration only: no fees, taxes, returns, or demand recommendation.
        const investment = quantity*cost, profit = quantity*(price-cost), margin = (price-cost)/price*100;
        result.dataset.tone = profit < 0 ? 'danger' : profit === 0 ? 'neutral' : 'positive';
        setText('ai-margin',number(margin)+'%');
        setText('ai-order-cost',money(investment));
        setText('ai-profit',money(profit));
        setText('ai-break-even',number(Math.ceil(Number((investment/price).toPrecision(12)))));
        setText('ai-margin-status',profit < 0 ? text('Selling below cost','سعر البيع أقل من التكلفة') : profit === 0 ? text('Selling at cost','سعر البيع يساوي التكلفة') : text('Before fees and returns','قبل الرسوم والمرتجعات'));
    }
    inputs.forEach(input => input.addEventListener('input',calculate));

    function selectMonth(index) {
        month = index;
        setText('ai-month-label',new Intl.DateTimeFormat(language === 'ar' ? 'ar-JO' : 'en', { month:'long', year:'numeric' }).format(dates[index]));
        setText('ai-month-units',number(values[index]));
        root.querySelectorAll('[data-month]').forEach(button => button.setAttribute('aria-pressed',String(Number(button.dataset.month) === index)));
    }
    function renderChart() {
        const chart = document.getElementById('ai-month-chart');
        chart.replaceChildren();
        chart.setAttribute('aria-label',text('Example monthly demand. Select a month.','طلب شهري توضيحي. اختار شهر.'));
        dates.forEach((date,index) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.dataset.month = String(index);
            button.style.setProperty('--bar-height',`${values[index]/40*124}px`);
            const fullDate = new Intl.DateTimeFormat(language === 'ar' ? 'ar-JO' : 'en', { month:'long',year:'numeric' }).format(date);
            button.setAttribute('aria-label',fullDate + ' · ' + number(values[index]) + text(' estimated units',' قطعة متوقعة'));
            const bar = document.createElement('span'); bar.setAttribute('aria-hidden','true');
            const label = document.createElement('span'); label.textContent = new Intl.DateTimeFormat(language === 'ar' ? 'ar-JO' : 'en',{ month:'short' }).format(date);
            button.append(bar,label);
            button.addEventListener('click',() => selectMonth(index));
            chart.append(button);
        });
        selectMonth(month);
    }

    const plans = {
        bundle: [['Give complementary products a shared offer.','اجمع المنتجات المكملة بعرض واحد.'],['Review a suggested pair, set bundle quantities and a price, then confirm before publishing. For example, a notebook and a pen can become one offer.','راجع المنتجات المقترحة وحدّد كميات الحزمة وسعرها، ثم أكّد قبل النشر. مثلًا، دفتر وقلم ممكن يصيروا بعرض واحد.']],
        transfer: [['Put stock closer to where it is needed.','خلّي البضاعة أقرب لمكان الحاجة.'],['Review a possible move from one verified location to another. Check the product, source, destination, and quantity before confirming a transfer.','راجع إمكانية نقل البضاعة بين فروعك المعتمدة. تأكد من المنتج وفرع المصدر والوجهة والكمية قبل تأكيد النقل.']],
        market: [['Give surplus stock another place to sell.','افتح فرصة جديدة لبيع الفائض.'],['Prepare a marketplace listing with a quantity and price you approve. Review the offer before publishing it to other buyers.','جهّز عرض بالسوق بكمية وسعر بتحددهم. راجع العرض قبل نشره للمشترين.']]
    };
    function renderPlan() {
        const entry = plans[plan];
        setText('ai-plan-title',text(...entry[0])); setText('ai-plan-copy',text(...entry[1]));
        root.querySelectorAll('[data-plan]').forEach(button => button.setAttribute('aria-pressed',String(button.dataset.plan === plan)));
    }
    root.querySelectorAll('[data-plan]').forEach(button => button.addEventListener('click',() => { plan = button.dataset.plan; renderPlan(); }));
    const answers = {
        analysis: ['Start with the supplier cost, quantity, and selling price. Purchase analysis brings together costs, profit, demand evidence, and timing so you can review a recommendation before placing an order.','ابدأ بتكلفة المورّد والكمية وسعر البيع. تحليل الشراء بجمع التكاليف والربح وأدلة الطلب والتوقيت حتى تراجع التوصية قبل ما تطلب.'],
        forecast: ['Choose your product and location. The forecast uses recorded delivered orders and supported factors to estimate future demand. Check the data quality and monthly outlook before planning stock.','اختار المنتج والفرع. التوقع يستخدم الطلبات المسلّمة المسجلة والعوامل المدعومة لتقدير الطلب القادم. راجع جودة البيانات والرسم الشهري قبل تخطيط المخزون.'],
        shopping: ['Yes. In the live marketplace assistant, you can upload a product photo and ask for similar available listings. You can also describe what you need in Arabic or English.','نعم. بالمساعد الفعلي في السوق، تقدر ترفع صورة منتج وتسأل عن عروض مشابهة ومتوفرة. وبتقدر توصف اللي بدك إياه بالعربي أو الإنجليزي.']
    };
    function renderAnswer() { setText('ai-chat-copy',text(...answers[prompt])); root.querySelectorAll('[data-prompt]').forEach(button => button.setAttribute('aria-pressed',String(button.dataset.prompt === prompt))); }
    root.querySelectorAll('[data-prompt]').forEach(button => button.addEventListener('click',() => { prompt = button.dataset.prompt; renderAnswer(); }));
    function updateLanguage(value) {
        language = value === 'ar' ? 'ar' : 'en';
        root.setAttribute('lang',language); root.setAttribute('dir',language === 'ar' ? 'rtl' : 'ltr');
        labels.forEach(label => { label.element.textContent = label[language]; });
        root.querySelector('[role="tablist"]').setAttribute('aria-label',text('AI services','خدمات الذكاء الاصطناعي'));
        document.title = text('Service AI | StockMind','خدمات الذكاء الاصطناعي | StockMind');
        calculate(); renderChart(); renderPlan(); renderAnswer();
    }
    window.addEventListener('stockMindLanguageChanged',event => updateLanguage(event.detail.language));
    updateLanguage(window.stockMindLanguage?.get() ?? document.documentElement.lang);
})();
