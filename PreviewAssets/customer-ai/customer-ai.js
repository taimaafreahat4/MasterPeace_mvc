(() => {
function mountAssistant() {
  const apps = [...document.querySelectorAll('[data-customer-ai]')];
  const app = apps.find(element => element.dataset.aiInitialized) || apps[0];
  if (!app) return;
  apps.filter(element => element !== app).forEach(element => element.remove());
  if (app.dataset.aiInitialized) return;

  const find = key => app.querySelector('[data-ai-' + key + ']');
  const panel = app.querySelector('.customer-ai-panel');
  const launcher = app.querySelector('.customer-ai-launcher');
  const body = find('body'), form = find('form'), input = find('input'), file = find('file');
  const scrollback = find('messages'), welcome = find('welcome'), notice = find('notice');
  const history = find('history-panel'), historyButton = find('history');
  const mic = find('mic'), voice = find('voice-mode'), voiceLanguage = find('voice-language');
  const SpeechInput = window.SpeechRecognition || window.webkitSpeechRecognition;
  const speech = window.speechSynthesis;
  const launcherMascot = app.querySelector('.customer-ai-launcher-mascot');
  if (!panel || !launcher || !form || !input) return;
  app.dataset.aiInitialized = 'true';
  if (app.parentElement !== document.body) document.body.append(app);
  const nativePopover = typeof panel.showPopover === 'function';
  const isOpen = () => nativePopover ? panel.matches(':popover-open') : panel.hasAttribute('data-ai-open');
  const copy = {
    en: {
      open:'Open StockMind AI', launcher:'Ask StockMind', close:'Close assistant', back:'Back to chat', new:'New conversation', history:'Conversation history',
      ready:'Ready to chat', offline:'Chat is unavailable', connecting:'Connecting…', welcome:'What can I help you find?',
      intro:'Ask about StockMind products or help using the site.', shop:'Find products', photo:'Search with a photo',
      sellerWelcome:'Merchant Copilot', sellerIntro:'Create listings, check buying decisions, review slow stock, change prices or count stock by voice.',
      copilotAdd:'Add product', copilotAddPrompt:'Add a product to my store: ', copilotSlow:'Slow stock', copilotSlowPrompt:'Show my slow stock', copilotCount:'Count stock', copilotCountPrompt:'I counted 40 units of ', copilotPurchase:'Purchase advice', copilotPurchasePrompt:'Should I buy 500 units of ',
      adminWelcome:'How can I help you manage StockMind?', adminIntro:'Ask about approvals, orders, delivery confirmations or store reports.',
      forecast:'Demand forecast', forecastPrompt:'How do I use the demand forecast?', approvals:'Product approvals', approvalsPrompt:'How many products are pending approval?', reports:'Store reports', reportsPrompt:'How do I finalize a monthly statement?',
      compare:'Compare options', orders:'Track my order', ordersPrompt:'Where is my order?', listings:'My listings', listingsPrompt:'Show my listings', generate:'Create a product image', message:'Message', placeholder:'Ask a product or store question…', attach:'Attach image',
      remove:'Remove image', mic:'Start microphone', stopMic:'Stop listening', send:'Send message', micLanguage:'Mic language',
      startVoice:'Start voice conversation', endVoice:'End voice conversation', listen:'Listen', speaking:'Reading the reply…',
      thinking:'Working on your reply…', listening:'Listening… tap the microphone to finish.',
      handsFree:'Listening… your message sends when you pause.', cancel:'Cancel', retry:'Try again', cancelled:'Request cancelled. Your draft is ready.',
      finishDraft:'Send or clear your draft before starting a voice conversation.',
      transcribed:'Voice captured. Review the message and press Send.', noSpeech:'I didn’t catch that. Try speaking again.',
      micDenied:'Allow microphone access in your browser to speak.', noMic:'Voice input is unavailable here. You can type your message.',
      voiceError:'Audio is unavailable for this reply.', audioReady:'Press Play to hear the reply.', audioLoading:'Preparing audio…',
      badFile:'Choose a JPG, PNG or WEBP image up to 10 MB.', imageSearch:'Find this product or a close match in StockMind.',
      generationPrompt:'Create an image of ', shopPrompt:'Help me find ', comparePrompt:'Help me compare ', historyEmpty:'No conversations yet. Start a chat and it will appear here.',
      historyError:'Could not load conversations. Try again.', chatError:'Could not send your message. Your draft is ready to retry.',
      timeout:'The AI took too long to reply. You can send your draft again.', limit:'Too many requests. Try again in a moment.',
      generationOff:'Image generation is unavailable right now. You can still upload an image for analysis.',
      download:'Download image', product:'View product', addCart:'Add to cart', addingCart:'Adding…', addedCart:'Added to cart',
      viewCart:'View cart', cartError:'Could not confirm the change. Check your cart before trying again.', cartUnavailable:'This listing is no longer available.',
      cartItemMissing:'This listing is no longer in your cart.', cartQuantityInvalid:'Enter a valid quantity.',
      cartQuantityUnavailable:'That quantity is outside the available stock or order limits.',
      cartRemoved:'Removed from your cart.', cartUpdating:'Updating cart…',
      cartQuantity:quantity => 'Cart quantity is now ' + quantity + '.',
      cartAdd:quantity => 'Add ' + quantity + ' to cart', cartSet:quantity => 'Set quantity to ' + quantity,
      cartIncrease:quantity => 'Increase by ' + quantity, cartDecrease:quantity => 'Decrease by ' + quantity,
      cartRemove:'Remove from cart', cartResults:'Cart listings',
      addFavorite:'Add to favorites', addingFavorite:'Saving…', addedFavorite:'Saved to favorites', viewFavorites:'View favorites',
      favoriteError:'Could not save this listing to favorites. Try again.', favoriteUnavailable:'This listing is no longer available.',
      thanks:'Feedback saved', helpful:'Helpful reply', unhelpful:'Unhelpful reply',
      uploadedPhoto:'Attached photo', same_photo:'Same catalog photo', similar_photo:'Visually similar',
      catalog_details:'Similar catalog details', results:'Available listings', categories:'Browse categories', nextSteps:'Useful links'
    },
    ar: {
      open:'افتح مساعد StockMind', launcher:'اسأل StockMind', close:'إغلاق المساعد', back:'العودة للمحادثة', new:'محادثة جديدة', history:'المحادثات السابقة',
      ready:'جاهز للمحادثة', offline:'المحادثة غير متاحة', connecting:'جارٍ الاتصال…', welcome:'كيف بقدر أساعدك؟',
      intro:'اسأل عن منتجات StockMind أو عن استخدام الموقع.', shop:'ابحث عن منتجات', photo:'ابحث بصورة',
      sellerWelcome:'مساعد التاجر', sellerIntro:'ضيفي المنتجات، حلّلي قرارات الشراء، راجعي الراكد والأسعار، واعملي جرد بالصوت.',
      copilotAdd:'إضافة منتج', copilotAddPrompt:'ضيف منتج جديد لمتجري: ', copilotSlow:'المخزون الراكد', copilotSlowPrompt:'شو الراكد عندي؟', copilotCount:'جرد بالصوت', copilotCountPrompt:'عدّيت 40 قطعة من ', copilotPurchase:'تحليل شراء', copilotPurchasePrompt:'شو رأيك أشتري 500 قطعة من ',
      adminWelcome:'كيف بقدر أساعدك بإدارة StockMind؟', adminIntro:'اسأل عن الموافقات والطلبات وإثباتات الاستلام وتقارير المتاجر.',
      forecast:'توقع الطلب', forecastPrompt:'كيف أستخدم توقع الطلب؟', approvals:'موافقات المنتجات', approvalsPrompt:'كم منتج بانتظار الموافقة؟', reports:'تقارير المتاجر', reportsPrompt:'كيف أعتمد الكشف الشهري؟',
      compare:'قارن الخيارات', orders:'تتبّع طلبي', ordersPrompt:'وين طلبي؟', listings:'عروضي', listingsPrompt:'ورجيني عروضي', generate:'أنشئ صورة منتج', message:'الرسالة', placeholder:'اسأل عن منتج أو عن الموقع…', attach:'إرفاق صورة',
      remove:'إزالة الصورة', mic:'تشغيل الميكروفون', stopMic:'إيقاف الاستماع', send:'إرسال الرسالة', micLanguage:'لغة الميكروفون',
      startVoice:'ابدأ محادثة صوتية', endVoice:'إنهاء المحادثة الصوتية', listen:'استمع', speaking:'عم أقرأ الرد…',
      thinking:'جارٍ تجهيز الرد…', listening:'عم بسمعك… اضغط الميكروفون لما تخلص.',
      handsFree:'عم بسمعك… الكلام بينرسل لما توقف عن الحكي.', cancel:'إلغاء', retry:'حاول مرة ثانية', cancelled:'تم إلغاء الطلب. مسودتك جاهزة.',
      finishDraft:'ابعث المسودة أو امسحها قبل ما تبدأ المحادثة الصوتية.',
      transcribed:'حوّلنا الصوت لنص. راجع الرسالة واضغط إرسال.', noSpeech:'ما سمعت الكلام بوضوح. جرّب مرة ثانية.',
      micDenied:'اسمح للمتصفح باستخدام الميكروفون حتى تقدر تحكي.', noMic:'الإدخال الصوتي غير متاح هون. بتقدر تكتب رسالتك.',
      voiceError:'الصوت غير متاح لهذا الرد.', audioReady:'اضغط تشغيل لتسمع الرد.', audioLoading:'جارٍ تجهيز الصوت…',
      badFile:'اختَر صورة JPG أو PNG أو WEBP بحجم 10 ميغابايت أو أقل.', imageSearch:'دوّر على المنتج بالصورة أو أقرب بديل في StockMind.',
      generationPrompt:'أنشئ صورة ', shopPrompt:'ساعدني ألاقي ', comparePrompt:'ساعدني أقارن بين ', historyEmpty:'ما في محادثات سابقة. ابدأ محادثة جديدة وراح تظهر هون.',
      historyError:'تعذّر تحميل المحادثات. جرّب مرة ثانية.', chatError:'تعذّر إرسال الرسالة. المسودة جاهزة لإعادة المحاولة.',
      timeout:'الرد تأخر. بتقدر تبعث المسودة مرة ثانية.', limit:'وصلت لحد الطلبات. جرّب بعد شوي.',
      generationOff:'إنشاء الصور غير متاح حاليًا. بتقدر ترفع صورة لتحليلها.',
      download:'تنزيل الصورة', product:'عرض المنتج', addCart:'أضف للسلة', addingCart:'عم نضيف…', addedCart:'انضاف للسلة',
      viewCart:'عرض السلة', cartError:'ما قدرنا نتأكد من التعديل. راجع السلة قبل ما تجرّب مرة ثانية.', cartUnavailable:'هذا العرض ما عاد متاح.',
      cartItemMissing:'هذا العرض ما عاد موجود في سلتك.', cartQuantityInvalid:'أدخل كمية صحيحة.',
      cartQuantityUnavailable:'الكمية المطلوبة خارج حدود الطلب أو المخزون المتاح.',
      cartRemoved:'انشال من السلة.', cartUpdating:'عم نعدّل السلة…',
      cartQuantity:quantity => 'الكمية بالسلة صارت ' + quantity + '.',
      cartAdd:quantity => 'أضف ' + quantity + ' للسلة', cartSet:quantity => 'خلّي الكمية ' + quantity,
      cartIncrease:quantity => 'زيد الكمية ' + quantity, cartDecrease:quantity => 'انقص الكمية ' + quantity,
      cartRemove:'إزالة من السلة', cartResults:'العروض في السلة',
      addFavorite:'أضف للمفضلة', addingFavorite:'عم نحفظ…', addedFavorite:'انحفظ بالمفضلة', viewFavorites:'عرض المفضلة',
      favoriteError:'ما قدرنا نحفظ العرض بالمفضلة. جرّب مرة ثانية.', favoriteUnavailable:'هذا العرض ما عاد متاح.',
      thanks:'تم حفظ التقييم', helpful:'رد مفيد', unhelpful:'رد غير مفيد',
      uploadedPhoto:'الصورة المرفقة', same_photo:'نفس صورة الكتالوج', similar_photo:'تشابه بالصورة',
      catalog_details:'تشابه بمواصفات الكتالوج', results:'العروض المتاحة', categories:'تصفّح التصنيفات', nextSteps:'روابط مفيدة'
    }
  };
  const listingActions = {
    cart: {
      endpoint:'/Cart/Set', href:'/Cart', count:'cartCount', event:'cartUpdated', icon:'cart-plus',
      label:'addCart', pending:'addingCart', done:'addedCart', view:'viewCart',
      error:'cartError', unavailable:'cartUnavailable'
    },
    favorites: {
      endpoint:'/Market/Favorite', href:'/Market/Favorites', count:'favoritesCount', event:'favoritesUpdated', icon:'heart',
      label:'addFavorite', pending:'addingFavorite', done:'addedFavorite', view:'viewFavorites',
      error:'favoriteError', unavailable:'favoriteUnavailable'
    }
  };
  const automaticActions = {
    ADD_TO_CART:['cart'],
    UPDATE_CART_QUANTITY:['cart'],
    ADD_TO_FAVORITES:['favorites'],
    ADD_TO_CART_AND_FAVORITES:['cart','favorites']
  };
  // Both guest lists use the same server session. Wait for one update to finish before starting the other.
  let listingUpdate = Promise.resolve();
  function listingActionLabel(action, command) {
    if (!command || command.quantity == null) return t(action.label);
    if (!command.requireExisting) return t('cartAdd')(command.quantity);
    if (command.operation === 'increase') return t('cartIncrease')(command.quantity);
    if (command.operation === 'decrease') return t('cartDecrease')(command.quantity);
    return command.quantity === 0 ? t('cartRemove') : t('cartSet')(command.quantity);
  }
  async function refreshCartPage() {
    const current = document.querySelector('[data-shopping-cart]');
    if (!current) return;
    try {
      const response = await fetch('/Cart', { cache:'no-store', signal:AbortSignal.timeout(5000) });
      if (!response.ok) return;
      const page = new DOMParser().parseFromString(await response.text(), 'text/html');
      const updated = page.querySelector('[data-shopping-cart]');
      if (updated) current.replaceWith(updated);
    } catch { /* The cart link is available if the page needs to be reopened. */ }
  }
  function addListing(destination, product, button, status, command) {
    if (button.disabled) return listingUpdate;
    const action = listingActions[destination];
    button.disabled = true;
    button.textContent = t(command?.requireExisting ? 'cartUpdating' : action.pending);
    status.textContent = '';
    listingUpdate = listingUpdate.then(async () => {
      let failure = action.error;
      try {
        const data = new FormData();
        data.set('__RequestVerificationToken', token());
        data.set('id', String(product.listingId));
        if (destination === 'cart') {
          const minimum = product.wholeLot ? 1 : Math.max(1, Number(product.minimumQuantity) || 1);
          data.set('quantity', String(command?.quantity ?? minimum));
          data.set('operation', command?.operation ?? 'increase');
          data.set('requireExisting', String(command?.requireExisting ?? false));
        } else {
          data.set('remove', 'false');
        }
        const response = await fetch(action.endpoint, {
          method:'POST', credentials:'same-origin', signal:AbortSignal.timeout(15000),
          headers:{ 'X-Requested-With':'XMLHttpRequest', 'Accept':'application/json' },
          body:data
        });
        if (response.status === 404 || response.status === 409) failure = action.unavailable;
        const result = await response.json().catch(() => ({}));
        if (destination === 'cart' && ['cartUnavailable', 'cartItemMissing', 'cartQuantityInvalid', 'cartQuantityUnavailable'].includes(result.error))
          failure = result.error;
        if (!response.ok || result.success !== true || !Number.isInteger(result[action.count])
            || (destination === 'cart' && !Number.isInteger(result.quantity))
            || (destination === 'favorites' && result.isFavorite !== true)) throw new Error();
        window.stockMindDatabaseHome ||= {};
        window.stockMindDatabaseHome[action.count] = result[action.count];
        window.dispatchEvent(new Event(action.event));
        const restoreFocus = document.activeElement === button;
        button.hidden = true;
        const link = document.createElement('a');
        link.href = action.href;
        link.textContent = t(action.view);
        const confirmation = destination === 'cart'
          ? result.quantity === 0 ? t('cartRemoved') : t('cartQuantity')(result.quantity)
          : t(action.done);
        status.replaceChildren(document.createTextNode(confirmation + ' '), link);
        if (restoreFocus) link.focus();
        if (destination === 'cart') await refreshCartPage();
        return confirmation;
      } catch {
        button.replaceChildren(icon(action.icon), document.createTextNode(listingActionLabel(action, command)));
        button.disabled = false;
        status.textContent = t(failure);
        return t(failure);
      }
    });
    return listingUpdate;
  }
  let language = 'en', status = null, conversation = null, busy = false, selectedFile = null;
  let referencedListing = null;
  let photoPreviewUrl = null, recognition = null, recognitionTimer = null, speaking = null, voiceMode = false;
  let activeRequest = null, noticeKey = null, canRetry = false;

  if (launcherMascot && window.matchMedia('(hover: hover) and (pointer: fine)').matches
      && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    const clamp = value => Math.max(-1, Math.min(1, value));
    const trackMascotEyes = event => {
      const rect = launcherMascot.getBoundingClientRect();
      const eyeCenterX = rect.left + rect.width * 0.5;
      const eyeCenterY = rect.top + rect.height * 0.448;
      const horizontalRange = Math.max(1, window.innerWidth * 0.38);
      const verticalRange = Math.max(1, window.innerHeight * 0.38);
      const x = clamp((event.clientX - eyeCenterX) / horizontalRange) * Math.min(1.5, rect.width * 0.0155);
      const y = clamp((event.clientY - eyeCenterY) / verticalRange) * Math.min(2.5, rect.height * 0.026);
      launcherMascot.style.setProperty('--ai-eye-x', x.toFixed(2) + 'px');
      launcherMascot.style.setProperty('--ai-eye-y', y.toFixed(2) + 'px');
    };
    const resetMascotEyes = () => {
      launcherMascot.style.setProperty('--ai-eye-x', '0px');
      launcherMascot.style.setProperty('--ai-eye-y', '0px');
    };
    document.addEventListener('pointermove', trackMascotEyes, { passive: true });
    window.addEventListener('blur', resetMascotEyes);
  }

  const t = key => copy[language][key] || copy.en[key];
  const token = () => form.querySelector('[name="__RequestVerificationToken"]').value;
  const scroll = () => { body.scrollTop = body.scrollHeight; };
  const icon = name => {
    const el = document.createElement('i');
    el.className = 'bi bi-' + name;
    el.setAttribute('aria-hidden', 'true');
    return el;
  };
  const report = (key, retry = false) => {
    noticeKey = key;
    canRetry = retry;
    notice.textContent = key ? t(key) : '';
    find('notice-box').hidden = !key;
    find('retry').hidden = !retry;
  };
  const syncVoiceMode = () => {
    voice.setAttribute('aria-pressed', String(voiceMode));
    find('voice-label').textContent = t(voiceMode ? 'endVoice' : 'startVoice');
    voice.disabled = busy && !voiceMode;
  };
  const syncStatus = () => {
    const ready = status?.enabled;
    find('status-label').textContent = t(status === null ? 'connecting' : ready ? 'ready' : 'offline');
    panel.dataset.connection = status === null ? 'pending' : ready ? 'ready' : 'offline';
    find('mode').hidden = !status?.imageGenerationConfigured;
    const role = status?.role;
    app.querySelector('[data-ai-copy="welcome"]').textContent = t(role === 'admin' ? 'adminWelcome' : role === 'seller' ? 'sellerWelcome' : 'welcome');
    app.querySelector('[data-ai-copy="intro"]').textContent = t(role === 'admin' ? 'adminIntro' : role === 'seller' ? 'sellerIntro' : 'intro');
    app.querySelectorAll('[data-ai-suggestion="listings"], [data-ai-suggestion="forecast"]').forEach(button => { button.hidden = role !== 'seller'; });
    app.querySelectorAll('[data-ai-merchant]').forEach(button => { button.hidden = role !== 'seller'; });
    app.querySelectorAll('[data-ai-suggestion="approvals"], [data-ai-suggestion="reports"]').forEach(button => { button.hidden = role !== 'admin'; });
    app.querySelector('[data-ai-suggestion="orders"]').hidden = role === 'admin';
    voice.hidden = !(SpeechInput && (speech || status?.voiceConfigured));
  };
  const syncLanguage = () => {
    language = document.documentElement.lang.startsWith('ar') ? 'ar' : 'en';
    app.dir = language === 'ar' ? 'rtl' : 'ltr';
    app.lang = language;
    app.querySelectorAll('[data-ai-copy]').forEach(el => { el.textContent = t(el.dataset.aiCopy); });
    app.querySelectorAll('[data-ai-label]').forEach(el => {
      el.setAttribute('aria-label', t(el.dataset.aiLabel));
      if (el.tagName === 'BUTTON') el.title = t(el.dataset.aiLabel);
    });
    input.placeholder = t('placeholder');
    if (!voiceLanguage.dataset.chosen) voiceLanguage.value = language === 'ar' ? 'ar-JO' : 'en-US';
    if (recognition) mic.setAttribute('aria-label', t('stopMic'));
    report(noticeKey, canRetry);
    syncStatus();
    syncVoiceMode();
  };
  const syncButtons = () => {
    find('send').disabled = busy || !!recognition || !(input.value.trim() || selectedFile);
    find('new').disabled = busy;
    historyButton.disabled = busy;
    find('upload').disabled = busy;
    find('clear-file').disabled = busy;
    mic.disabled = busy || !SpeechInput;
    input.readOnly = busy || !!recognition;
    syncVoiceMode();
    input.style.height = 'auto';
    input.style.height = Math.min(input.scrollHeight + 2, 104) + 'px';
  };
  const setHistory = shown => {
    history.hidden = !shown;
    historyButton.setAttribute('aria-expanded', String(shown));
  };
  async function fetchStatus() {
    try {
      const response = await fetch('/api/customer-ai/status', { cache:'no-store', signal:AbortSignal.timeout(6000) });
      status = response.ok ? await response.json() : {};
    } catch { status = {}; }
    syncStatus();
  }
  function stopVoice() {
    const job = speaking;
    speaking = null;
    if (!job) return;
    job.controller.abort();
    job.audio?.pause();
    job.audio?.remove();
    if (job.url) URL.revokeObjectURL(job.url);
    if (job.utterance) speech.cancel();
    job.button?.setAttribute('aria-pressed', 'false');
  }
  async function speak(text, id, button, resume = false) {
    if (speaking?.button === button) { endVoiceMode(); report(); return; }
    discardRecognition();
    stopVoice();
    const job = { controller:new AbortController(), button };
    speaking = job;
    button.setAttribute('aria-pressed', 'true');
    const arabic = (text.match(/\p{Script=Arabic}/gu)?.length || 0) > (text.match(/[a-z]/gi)?.length || 0);
    const locale = arabic ? 'ar' : 'en';
    const voices = speech?.getVoices() || [];
    const match = voices.find(item => item.lang.toLowerCase() === (arabic ? 'ar-jo' : 'en-us'))
      || voices.find(item => item.lang.toLowerCase().split('-')[0] === locale);
    const finish = () => {
      if (speaking !== job) return;
      stopVoice();
      report();
      if (resume && voiceMode && !document.hidden && isOpen() && history.hidden && !input.value.trim()) startRecognition();
    };
    const fail = () => {
      if (speaking !== job) return;
      endVoiceMode();
      report('voiceError');
    };
    const playServerVoice = async () => {
      if (speaking !== job) return;
      try {
        if (!status?.voiceConfigured) throw new Error();
        report('audioLoading');
        const response = await fetch('/api/customer-ai/messages/' + id + '/voice', {
          method:'POST', headers:{ RequestVerificationToken:token() },
          signal:AbortSignal.any([job.controller.signal, AbortSignal.timeout(35000)])
        });
        if (!response.ok) throw new Error();
        const blob = await response.blob();
        if (speaking !== job) return;
        job.url = URL.createObjectURL(blob);
        job.audio = new Audio(job.url);
        job.audio.controls = true;
        job.audio.addEventListener('play', () => { if (speaking === job) report('speaking'); });
        job.audio.addEventListener('ended', finish);
        job.audio.addEventListener('error', fail);
        button.closest('.customer-ai-message-content').appendChild(job.audio);
        try { await job.audio.play(); }
        catch { if (speaking === job) report('audioReady'); }
      } catch { fail(); }
    };
    if (!speech || !match) { await playServerVoice(); return; }
    try {
      job.utterance = new SpeechSynthesisUtterance(text.slice(0, 1500));
      job.utterance.voice = match;
      job.utterance.lang = match.lang;
      job.utterance.onstart = () => { if (speaking === job) report('speaking'); };
      job.utterance.onend = finish;
      job.utterance.onerror = playServerVoice;
      speech.speak(job.utterance);
    } catch {
      await playServerVoice();
    }
  }
  function resetRecognition() {
    clearTimeout(recognitionTimer);
    recognition = null;
    mic.setAttribute('aria-pressed', 'false');
    mic.setAttribute('aria-label', t('mic'));
    voiceLanguage.disabled = false;
    syncButtons();
  }
  function discardRecognition() {
    const listening = recognition;
    if (!listening) return;
    resetRecognition();
    listening.abort();
  }
  function endVoiceMode() {
    voiceMode = false;
    discardRecognition();
    stopVoice();
    syncVoiceMode();
  }
  function startRecognition() {
    if (recognition) { recognition.stop(); return; }
    if (busy || !isOpen() || document.hidden) return;
    if (!SpeechInput) { endVoiceMode(); report('noMic'); return; }
    stopVoice();
    const service = new SpeechInput();
    recognition = service;
    service.lang = voiceLanguage.value;
    service.interimResults = true;
    service.continuous = false;
    const draft = input.value.trim();
    let finalText = '', failed = false;
    service.onresult = event => {
      if (recognition !== service) return;
      const results = Array.from(event.results);
      const transcript = results.map(result => result[0].transcript).join(' ').trim();
      finalText = results.filter(result => result.isFinal).map(result => result[0].transcript).join(' ').trim();
      input.value = [draft, transcript].filter(Boolean).join(' ').slice(0, input.maxLength);
      syncButtons();
    };
    service.onerror = event => {
      if (recognition !== service) return;
      failed = true;
      report(event.error === 'not-allowed' || event.error === 'service-not-allowed' ? 'micDenied'
        : event.error === 'no-speech' ? 'noSpeech' : 'noMic');
    };
    service.onend = () => {
      if (recognition !== service) return;
      resetRecognition();
      input.value = [draft, finalText].filter(Boolean).join(' ').slice(0, input.maxLength);
      syncButtons();
      if (!failed && finalText && voiceMode) { form.requestSubmit(); return; }
      if (voiceMode) endVoiceMode();
      if (!failed) report(finalText ? 'transcribed' : 'noSpeech');
      input.focus();
    };
    try {
      service.start();
      recognitionTimer = setTimeout(() => { if (recognition === service) service.stop(); }, 25000);
      voiceLanguage.disabled = true;
      mic.setAttribute('aria-pressed', 'true');
      mic.setAttribute('aria-label', t('stopMic'));
      report(voiceMode ? 'handsFree' : 'listening');
      syncButtons();
    } catch { endVoiceMode(); report('noMic'); }
  }

  const clearAttachment = () => {
    file.value = '';
    selectedFile = null;
    if (photoPreviewUrl) URL.revokeObjectURL(photoPreviewUrl);
    photoPreviewUrl = null;
    find('file-thumb').removeAttribute('src');
    find('file-preview').hidden = true;
    find('file-name').textContent = '';
    syncButtons();
  };
  function onClose() {
    endVoiceMode();
    setHistory(false);
    launcher.setAttribute('aria-expanded', 'false');
    launcher.focus();
  }
  function hide() {
    if (!isOpen()) return;
    if (nativePopover) panel.hidePopover();
    else {
      panel.removeAttribute('data-ai-open');
      onClose();
    }
  }
  function addMessage(role, text, id, attachments = []) {
    welcome.hidden = true;
    const row = document.createElement('div');
    row.className = 'customer-ai-message customer-ai-message--' + role;
    const content = document.createElement('div');
    content.className = 'customer-ai-message-content';
    const bubble = document.createElement('div');
    bubble.className = 'customer-ai-bubble';
    bubble.dir = 'auto';
    for (const attachment of attachments) {
      if (!attachment) continue;
      const url = attachment === photoPreviewUrl ? attachment : safeUrl(attachment);
      if (!url) continue;
      const image = new Image();
      image.src = url;
      image.alt = t('uploadedPhoto');
      image.className = 'customer-ai-message-image';
      image.draggable = false;
      bubble.classList.add('has-photo');
      bubble.append(image);
    }
    const caption = document.createElement('div');
    caption.className = 'customer-ai-caption';
    caption.textContent = role === 'assistant' ? text.replace(/\*\*(.*?)\*\*/g, '$1') : text;
    bubble.append(caption);
    content.append(bubble);
    let listen;
    if (role === 'assistant' && id) {
      const actions = document.createElement('div');
      actions.className = 'customer-ai-message-actions';
      listen = document.createElement('button');
      listen.type = 'button';
      listen.append(icon('volume-up'), document.createTextNode(t('listen')));
      listen.setAttribute('aria-pressed', 'false');
      listen.hidden = !(speech || status?.voiceConfigured);
      listen.addEventListener('click', () => speak(bubble.textContent, id, listen));
      actions.append(listen);
      for (const rating of [5, 1]) {
        const button = document.createElement('button');
        button.type = 'button';
        button.append(icon(rating === 5 ? 'hand-thumbs-up' : 'hand-thumbs-down'));
        button.setAttribute('aria-label', t(rating === 5 ? 'helpful' : 'unhelpful'));
        button.addEventListener('click', async () => {
          try {
            const response = await fetch('/api/customer-ai/messages/feedback', {
              method:'POST', headers:{ 'Content-Type':'application/json', RequestVerificationToken:token() },
              body:JSON.stringify({ messageId:id, rating })
            });
            if (response.ok) {
              actions.querySelectorAll('button:not(:first-child)').forEach(item => item.remove());
              actions.append(document.createTextNode(t('thanks')));
            }
          } catch { /* Feedback remains available to retry. */ }
        });
        actions.append(button);
      }
      content.append(actions);
    }
    row.append(content);
    scrollback.append(row);
    return { row, listen, content };
  }
  const safeUrl = (value, local = true) => {
    if (!value) return '';
    try {
      const url = new URL(value, location.origin);
      if (local ? url.origin === location.origin : ['http:', 'https:'].includes(url.protocol)) return url.href;
    } catch { /* Ignore malformed URLs. */ }
    return '';
  };
  let pendingCopilot = null;
  const listingDraftDatabase = 'StockMindAiListingDrafts';
  async function saveSellerListingDraft(fields, image) {
    if (!window.indexedDB) throw new Error('Draft storage is unavailable in this browser.');
    const id = crypto.randomUUID ? crypto.randomUUID() : Date.now().toString(36) + Math.random().toString(36).slice(2);
    const database = await new Promise((resolve, reject) => {
      const request = indexedDB.open(listingDraftDatabase, 1);
      request.onupgradeneeded = () => {
        if (!request.result.objectStoreNames.contains('drafts')) request.result.createObjectStore('drafts', { keyPath:'id' });
      };
      request.onsuccess = () => resolve(request.result);
      request.onerror = () => reject(request.error || new Error('Could not open draft storage.'));
    });
    try {
      await new Promise((resolve, reject) => {
        const transaction = database.transaction('drafts', 'readwrite');
        transaction.objectStore('drafts').put({
          id, createdAt:Date.now(), fields,
          image:image && image.size <= 5 * 1024 * 1024 ? image : null
        });
        transaction.oncomplete = resolve;
        transaction.onerror = () => reject(transaction.error || new Error('Could not save the product draft.'));
        transaction.onabort = () => reject(transaction.error || new Error('Could not save the product draft.'));
      });
    } finally { database.close(); }
    return id;
  }
  async function openListingPreview(fields, image, imageUrl) {
    if (!image && imageUrl) {
      const url = safeUrl(imageUrl);
      if (url) {
        const response = await fetch(url);
        if (response.ok) {
          const blob = await response.blob();
          image = new File([blob], 'product-photo.' + (blob.type === 'image/png' ? 'png' : blob.type === 'image/webp' ? 'webp' : 'jpg'), { type:blob.type });
        }
      }
    }
    const draftId = await saveSellerListingDraft(fields, image);
    location.assign('/Seller/Listings?add=true&aiDraft=' + encodeURIComponent(draftId) + '#listing-form');
  }
  function renderCopilotProposal(target, proposal, messageId, attachment) {
    const ar = language === 'ar';
    const card = document.createElement('section');
    let feedbackForVoice = '';
    card.className = 'customer-ai-copilot-preview';
    const heading = document.createElement('strong');
    heading.textContent = proposal.title;
    card.append(heading);
    const data = document.createElement('div'); data.className = 'customer-ai-copilot-data';
    const addLine = (label, value) => {
      const row = document.createElement('div'); row.className = 'customer-ai-copilot-row';
      const name = document.createElement('span'); name.textContent = label;
      const info = document.createElement('b'); info.textContent = value ?? (ar ? 'غير محدد' : 'Not specified');
      row.append(name, info); data.append(row);
    };
    const money = value => value == null ? null : 'JOD ' + Number(value).toFixed(2);
    if (proposal.listing) {
      const fields = proposal.listing;
      const image = safeUrl(proposal.imageUrl);
      if (image) { const photo = new Image(); photo.src = image; photo.alt = fields.name; photo.className = 'customer-ai-copilot-photo'; card.append(photo); }
      addLine(ar ? 'المنتج' : 'Product', fields.name);
      addLine(ar ? 'الفئة' : 'Category', fields.category);
      addLine(ar ? 'الكمية' : 'Quantity', fields.quantity);
      addLine(ar ? 'سعر القطعة' : 'Price per unit', money(fields.price));
      addLine(ar ? 'البيع' : 'Selling method', fields.wholeLot ? 'Whole lot' : 'Buy by quantity');
      addLine(ar ? 'الحالة' : 'Condition', fields.condition);
      if (fields.description) addLine(ar ? 'الوصف' : 'Description', fields.description);
    } else {
      for (const change of proposal.changes || []) {
        const format = proposal.kind === 'stock' ? value => String(value) : money;
        addLine(change.name, format(change.before) + ' → ' + format(change.after));
        if (proposal.kind === 'stock') {
          feedbackForVoice = ar
            ? `جرد ${change.name}، العدد السابق ${change.before} والعدد الجديد ${change.after}. احكي تأكيد للحفظ أو إلغاء.`
            : `Stock count for ${change.name}, from ${change.before} to ${change.after}. Say confirm to save or cancel.`;
        }
        if (change.quantity != null) addLine(ar ? 'الكمية وطريقة البيع' : 'Quantity and selling method', change.quantity + ' · ' + (change.wholeLot ? 'Whole lot' : 'Buy by quantity'));
      }
    }
    card.append(data);
    const feedback = document.createElement('p'); feedback.className = 'customer-ai-copilot-status';
    feedback.setAttribute('role', 'status');
    feedback.textContent = proposal.missing || (ar ? 'راجعي البيانات قبل التأكيد.' : 'Review the information before confirming.');
    card.append(feedback);
    const controls = document.createElement('div'); controls.className = 'customer-ai-copilot-controls';
    const confirm = document.createElement('button'); confirm.type = 'button'; confirm.textContent = ar ? 'تأكيد · Confirm' : 'Confirm'; confirm.disabled = !proposal.ready;
    const edit = document.createElement('button'); edit.type = 'button'; edit.textContent = ar ? 'تعديل · Edit' : 'Edit';
    const cancel = document.createElement('button'); cancel.type = 'button'; cancel.textContent = ar ? 'إلغاء' : 'Cancel';
    controls.append(confirm, edit, cancel); card.append(controls); target.append(card);
    if (feedbackForVoice) card.dataset.voiceReview = feedbackForVoice;
    let confirmed = false;
    async function apply(undo = false) {
      confirm.disabled = edit.disabled = cancel.disabled = true;
      try {
        const response = await fetch('/api/customer-ai/copilot/confirm', { method:'POST', headers:{ 'Content-Type':'application/json', RequestVerificationToken:token() }, body:JSON.stringify({messageId, undo}) });
        const result = await response.json().catch(() => ({}));
        if (!response.ok || result.status !== 'completed') throw new Error(result.message || (ar ? 'تعذر تنفيذ التغيير.' : 'Could not apply the change.'));
        confirmed = !undo;
        if (pendingCopilot?.messageId === messageId) pendingCopilot = null;
        feedback.textContent = undo ? (ar ? 'تم التراجع عن الأسعار.' : 'Prices restored.') : proposal.kind === 'listing' || proposal.kind === 'surplus'
          ? (ar ? 'تم الإرسال لمراجعة الإدارة.' : 'Submitted for admin approval.') : (ar ? 'تم حفظ التغيير بنجاح.' : 'Change saved successfully.');
        controls.replaceChildren();
        if (result.canUndo) {
          const button = document.createElement('button'); button.type = 'button'; button.textContent = 'Undo';
          button.addEventListener('click', async () => { button.disabled = true; await apply(true); if (confirmed) button.disabled = false; }); controls.append(button);
        }
        if (safeUrl(result.url)) { const link = document.createElement('a'); link.href = safeUrl(result.url); link.textContent = ar ? 'فتح الصفحة' : 'Open page'; controls.append(link); }
        if (voiceMode && isOpen() && !document.hidden) {
          const listen = target.querySelector('.customer-ai-message-actions button[aria-pressed]');
          if (listen) await speak(feedback.textContent, messageId, listen, true);
          else startRecognition();
        }
      } catch (error) { feedback.textContent = error.message; if (!confirmed) { confirm.disabled = !proposal.ready; edit.disabled = cancel.disabled = false; } }
    }
    confirm.addEventListener('click', () => apply());
    edit.addEventListener('click', async () => {
      if (proposal.listing) {
        try { await openListingPreview(proposal.listing, attachment, proposal.imageUrl); }
        catch { feedback.textContent = ar ? 'تعذر فتح المسودة. أعيدي المحاولة.' : 'Could not open the draft.'; }
      } else { pendingCopilot = null; input.value = ar ? 'عدّل المعاينة: ' : 'Revise preview: '; input.focus(); }
    });
    cancel.addEventListener('click', () => { controls.remove(); if (pendingCopilot?.messageId === messageId) pendingCopilot = null; feedback.textContent = ar ? 'تم إلغاء المعاينة.' : 'Preview cancelled.'; });
    pendingCopilot = proposal.ready ? { messageId, confirm, cancel } : null;
  }
  function addResults(target, products, images, categories, actions, cartCommand) {
    const listingCards = new Map();
    if (products?.length) {
      const grid = document.createElement('div');
      grid.className = 'customer-ai-products';
      const heading = document.createElement('strong');
      heading.className = 'customer-ai-results-title';
      heading.textContent = t(cartCommand?.requireExisting ? 'cartResults' : 'results');
      target.append(heading);
      products.forEach(product => {
        const url = safeUrl(product.productUrl);
        if (!url) return;
        const card = document.createElement('article');
        card.className = 'customer-ai-product-card';
        const link = document.createElement('a');
        link.href = url;
        const photo = safeUrl(product.imageUrl, false);
        if (photo) { const img = new Image(); img.alt = ''; img.loading = 'lazy'; img.src = photo; link.append(img); }
        const title = document.createElement('strong');
        title.textContent = product.name;
        const detail = document.createElement('small');
        detail.textContent = product.category + ' · ' + product.store;
        const price = document.createElement('span');
        price.className = 'customer-ai-product-price';
        price.textContent = product.currency + ' ' + Number(product.price).toFixed(2) + (product.wholeLot
          ? (language === 'ar' ? ' / الدفعة' : ' / lot') + (product.lotUnits ? ` (${product.lotUnits} ${language === 'ar' ? 'قطعة' : 'units'})` : '')
          : (language === 'ar' ? ' / القطعة' : ' / unit'));
        link.append(title, detail, price);
        if (Number.isInteger(product.stockUnits)) {
          const stock = document.createElement('small');
          stock.textContent = product.wholeLot
            ? (language === 'ar' ? 'دفعة واحدة متاحة' : '1 lot available')
            : (language === 'ar' ? `${product.stockUnits} قطعة متاحة` : `${product.stockUnits} units available`);
          link.append(stock);
        }
        if (product.match && copy.en[product.match]) {
          const badge = document.createElement('span');
          badge.className = 'customer-ai-match';
          badge.textContent = t(product.match);
          link.append(badge);
        }
        const action = document.createElement('span');
        action.className = 'customer-ai-product-action';
        action.append(document.createTextNode(t('product')), icon(language === 'ar' ? 'arrow-left' : 'arrow-right'));
        link.append(action);
        card.append(link);
        if (status?.role !== 'admin' && Number.isSafeInteger(product.listingId) && product.listingId > 0 && product.isAvailable) {
          const actions = {};
          for (const [destination, settings] of Object.entries(listingActions)) {
            if (cartCommand?.requireExisting && destination !== 'cart') continue;
            const command = destination === 'cart' ? cartCommand : null;
            const button = document.createElement('button');
            button.type = 'button';
            button.className = destination === 'favorites' ? 'customer-ai-add-cart customer-ai-add-favorite' : 'customer-ai-add-cart';
            button.append(icon(settings.icon), document.createTextNode(listingActionLabel(settings, command)));
            const status = document.createElement('span');
            status.className = 'customer-ai-cart-status';
            status.setAttribute('role', 'status');
            const run = () => addListing(destination, product, button, status, command);
            button.addEventListener('click', run);
            actions[destination] = run;
            card.append(button, status);
          }
          listingCards.set(product.listingId, actions);
        }
        grid.append(card);
      });
      target.append(grid);
    }
    if (categories?.length) {
      const links = document.createElement('nav');
      links.className = 'customer-ai-category-links';
      links.setAttribute('aria-label', t('categories'));
      for (const category of categories) {
        const url = safeUrl(category.url);
        if (!url) continue;
        const link = document.createElement('a');
        link.href = url;
        link.textContent = category.name;
        links.append(link);
      }
      target.append(links);
    }
    if (actions?.length) {
      const links = document.createElement('nav');
      links.className = 'customer-ai-category-links customer-ai-action-links';
      links.setAttribute('aria-label', t('nextSteps'));
      for (const action of actions) {
        const url = safeUrl(action.url);
        if (!url) continue;
        const link = document.createElement('a');
        link.href = url;
        link.append(document.createTextNode(action.label), icon(language === 'ar' ? 'arrow-left' : 'arrow-right'));
        links.append(link);
      }
      target.append(links);
    }
    (images || []).forEach(image => {
      const url = safeUrl(image.url);
      if (!url) return;
      const link = document.createElement('a');
      link.className = 'customer-ai-generated';
      link.href = url;
      link.download = '';
      const img = new Image();
      img.src = url;
      img.alt = t('download');
      link.append(img, document.createTextNode(t('download')));
      target.append(link);
    });
    return listingCards;
  }
  async function send(event) {
    event.preventDefault();
    const draft = input.value.trim();
    const attachment = selectedFile;
    const spokenCommand = draft.normalize("NFKD").replace(/[\u0640\u064B-\u065F]/g, "").trim();
    if (busy || recognition || (!draft && !attachment)) return;
    if (pendingCopilot && !attachment && /^(confirm|تأكيد|تاكيد|أكد|اكد|أؤكد|اوافق|أوافق|نفذ|نفّذ)[.!؟]*$/i.test(spokenCommand)) {
      input.value = ''; syncButtons(); pendingCopilot.confirm.click(); return;
    }
    if (pendingCopilot && !attachment && /^(cancel|إلغاء|الغاء|الغي|ألغي)[.!؟]*$/i.test(spokenCommand)) {
      input.value = ''; syncButtons(); pendingCopilot.cancel.click(); return;
    }
    stopVoice();
    report();
    pendingCopilot = null;
    const voiceTurn = voiceMode;
    const data = new FormData();
    const text = draft || t('imageSearch');
    data.set('message', text);
    data.set('uiLanguage', language);
    const productPage = /^\/market\/details\/(\d+)\/?$/i.exec(location.pathname);
    if (productPage) data.set('pageListingId', productPage[1]);
    if (voiceTurn) data.set('voiceTurn', 'true');
    if (attachment) data.set('image', attachment);
    if (conversation) data.set('conversationId', conversation);
    if (referencedListing) data.set('referencedListingId', String(referencedListing));
    data.set('__RequestVerificationToken', token());
    busy = true;
    const request = new AbortController();
    activeRequest = request;
    let spokenReply;
    find('typing').hidden = false;
    const pending = addMessage('user', text, null, attachment ? [photoPreviewUrl] : []);
    input.value = '';
    find('file-preview').hidden = true;
    syncButtons();
    scroll();
    try {
      const response = await fetch('/api/customer-ai/chat', {
        method:'POST', body:data, signal:AbortSignal.any([request.signal, AbortSignal.timeout(135000)])
      });
      const result = await response.json().catch(() => ({}));
      if (request.signal.aborted) throw request.signal.reason;
      if (!response.ok) {
        const failure = response.status === 504 ? 'timeout' : response.status === 429 ? 'limit'
          : result.message?.startsWith('Image generation is currently unavailable') ? 'generationOff' : 'chatError';
        throw new Error(failure);
      }
      conversation = result.conversationId;
      const uploadedUrl = safeUrl(result.uploadedImage?.url);
      const pendingPhoto = pending.row.querySelector('.customer-ai-message-image');
      if (uploadedUrl && pendingPhoto) pendingPhoto.src = uploadedUrl;
      const answer = addMessage('assistant', result.message, result.messageId);
      const listingCards = addResults(answer.content, result.products, result.generatedImages, result.categories, result.links, result.cartCommand);
      if (result.products?.length) referencedListing = result.products.length === 1 ? result.products[0].listingId : null;
      find('typing').hidden = true;
      scroll();
      if (result.proposal) {
        renderCopilotProposal(answer.content, result.proposal, result.messageId, attachment);
      } else if (result.listingDraft) {
        try {
          const draftId = await saveSellerListingDraft(result.listingDraft, attachment);
          await new Promise(resolve => window.setTimeout(resolve, 650));
          window.location.assign('/Seller/Listings?add=true&aiDraft=' + encodeURIComponent(draftId) + '#listing-form');
          return;
        } catch {
          const links = document.createElement('nav');
          links.className = 'customer-ai-category-links customer-ai-action-links';
          const link = document.createElement('a');
          link.href = '/Seller/Listings?add=true#listing-form';
          link.textContent = language === 'ar' ? 'افتحي نموذج إضافة المنتج' : 'Open the add product form';
          links.append(link);
          answer.content.append(links);
        }
      }
      if (result.navigateUrl && safeUrl(result.navigateUrl)) {
        clearAttachment();
        location.assign(safeUrl(result.navigateUrl));
        return;
      }
      const selectedActions = listingCards.get(result.autoApplyListingId);
      const confirmations = [];
      for (const destination of automaticActions[result.intent] ?? []) {
        if (request.signal.aborted) break;
        const confirmation = await selectedActions?.[destination]?.();
        if (confirmation) confirmations.push(confirmation);
      }
      clearAttachment();
      if (voiceTurn && answer.listen && !answer.listen.hidden)
        spokenReply = { text:[answer.content.querySelector('[data-voice-review]')?.dataset.voiceReview || result.message.replace(/\*\*/g, ''), ...confirmations].join(' '), id:result.messageId, button:answer.listen };
    } catch (error) {
      pending.row.remove();
      input.value = draft;
      find('file-preview').hidden = !attachment;
      welcome.hidden = !!scrollback.childElementCount;
      endVoiceMode();
      report(request.signal.aborted ? 'cancelled' : error.name === 'TimeoutError' ? 'timeout'
        : copy.en[error.message] ? error.message : 'chatError', true);
    } finally {
      activeRequest = null;
      busy = false;
      find('typing').hidden = true;
      syncButtons();
      scroll();
      if (isOpen() && !document.hidden && voiceMode && spokenReply)
        void speak(spokenReply.text, spokenReply.id, spokenReply.button, true);
      else if (isOpen() && document.activeElement === document.body) input.focus();
    }
  }
  async function loadHistory() {
    endVoiceMode();
    setHistory(true);
    const list = find('history-list');
    list.textContent = t('connecting');
    try {
      const response = await fetch('/api/customer-ai/conversations');
      if (!response.ok) throw new Error();
      const entries = await response.json();
      list.textContent = entries.length ? '' : t('historyEmpty');
      for (const entry of entries) {
        const button = document.createElement('button');
        button.type = 'button';
        button.textContent = entry.title;
        button.addEventListener('click', async () => {
          try {
            const detailResponse = await fetch('/api/customer-ai/conversations/' + entry.conversationId);
            if (!detailResponse.ok) throw new Error();
            const detail = await detailResponse.json();
            if (history.hidden || busy || !isOpen()) return;
            stopVoice();
            report();
            conversation = detail.conversationId;
            referencedListing = null;
            input.value = '';
            clearAttachment();
            scrollback.replaceChildren();
            welcome.hidden = !!detail.messages.length;
            for (const message of detail.messages) {
              const rendered = addMessage(message.role, message.content, message.messageId, message.attachments?.map(item => item.url));
              addResults(rendered.content, message.products, message.generatedImages);
              if (message.role === 'assistant' && message.products?.length)
                referencedListing = message.products.length === 1 ? message.products[0].listingId : null;
            }
            setHistory(false);
            scroll();
            input.focus();
          } catch { list.textContent = t('historyError'); }
        });
        list.append(button);
      }
    } catch { list.textContent = t('historyError'); }
  }
  function onOpen() {
    launcher.setAttribute('aria-expanded', 'true');
    fetchStatus();
    syncButtons();
    if (matchMedia('(pointer:fine)').matches) input.focus();
    else find('close').focus();
  }
  if (nativePopover) {
    panel.addEventListener('toggle', () => { if (isOpen()) onOpen(); else onClose(); });
    if (isOpen()) onOpen();
  } else {
    launcher.addEventListener('click', () => {
      if (isOpen()) { hide(); return; }
      panel.setAttribute('data-ai-open', '');
      onOpen();
    });
    find('close').addEventListener('click', hide);
  }
  panel.addEventListener('keydown', event => {
    if (event.key !== 'Escape') return;
    if (!history.hidden) { setHistory(false); historyButton.focus(); }
    else hide();
  });
  find('upload').addEventListener('click', () => file.click());
  find('upload-action').addEventListener('click', () => file.click());
  function selectPhoto(attachment) {
    if (!attachment) return;
    if (!['image/jpeg','image/png','image/webp'].includes(attachment.type) || attachment.size > 10 * 1024 * 1024) {
      clearAttachment(); report('badFile'); return;
    }
    if (photoPreviewUrl) URL.revokeObjectURL(photoPreviewUrl);
    selectedFile = attachment;
    photoPreviewUrl = URL.createObjectURL(attachment);
    find('file-thumb').src = photoPreviewUrl;
    find('file-name').textContent = attachment.name;
    find('file-preview').hidden = false;
    report();
    syncButtons();
  }
  file.addEventListener('change', () => selectPhoto(file.files?.[0]));
  const cameraFile = find('camera-file');
  find('camera')?.addEventListener('click', () => {
    cameraFile.click();
  });
  cameraFile?.addEventListener('change', () => {
    const captured = cameraFile.files?.[0];
    if (captured && status?.role === 'seller' && !input.value.trim()) input.value = language === 'ar' ? 'ضيف منتج من الصورة' : 'Create a product from this photo';
    selectPhoto(captured);
    cameraFile.value = '';
  });
  find('clear-file').addEventListener('click', clearAttachment);
  find('new').addEventListener('click', () => {
    endVoiceMode();
    conversation = null;
    pendingCopilot = null;
    referencedListing = null;
    scrollback.replaceChildren();
    welcome.hidden = false;
    input.value = '';
    clearAttachment();
    report();
    setHistory(false);
    body.scrollTop = 0;
    input.focus();
  });
  historyButton.addEventListener('click', () => history.hidden ? loadHistory() : setHistory(false));
  find('history-close').addEventListener('click', () => { setHistory(false); historyButton.focus(); });
  app.querySelectorAll('[data-ai-suggestion], [data-ai-mode]').forEach(button => button.addEventListener('click', () => {
    input.value = t((button.dataset.aiSuggestion || 'generation') + 'Prompt');
    input.focus();
    syncButtons();
  }));
  mic.addEventListener('click', () => startRecognition());
  voiceLanguage.addEventListener('change', () => { voiceLanguage.dataset.chosen = 'true'; });
  voice.addEventListener('click', () => {
    if (voiceMode) { endVoiceMode(); report(); return; }
    if (input.value.trim() && !recognition) { report('finishDraft'); return; }
    voiceMode = true;
    syncVoiceMode();
    if (!recognition) startRecognition();
    else report('handsFree');
  });
  find('cancel').addEventListener('click', () => activeRequest?.abort());
  find('retry').addEventListener('click', () => form.requestSubmit());
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && (voiceMode || recognition)) { endVoiceMode(); report(); }
  });
  input.addEventListener('input', syncButtons);
  input.addEventListener('keydown', event => {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
      event.preventDefault();
      form.requestSubmit();
    }
  });
  form.addEventListener('submit', send);
  window.addEventListener('stockMindLanguageChanged', syncLanguage);
  if (!SpeechInput) mic.classList.add('is-unavailable');
  syncLanguage();
  syncButtons();
}

mountAssistant();
// Some dashboards fetch the navbar after the page has loaded. Mount their assistant
// when its markup arrives, as scripts inside the inserted fragment would be inert.
new MutationObserver(records => {
  for (const record of records) {
    for (const node of record.addedNodes) {
      if (node.nodeType === Node.ELEMENT_NODE
          && (node.matches('[data-customer-ai]') || node.querySelector('[data-customer-ai]'))) {
        mountAssistant();
        return;
      }
    }
  }
}).observe(document.body, { childList:true, subtree:true });
})();
