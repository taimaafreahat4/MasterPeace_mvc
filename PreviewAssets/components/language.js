/* Stock Mind language switcher.
 * Keeps the selected language for the whole site and applies RTL safely for Arabic.
 */
(function () {
    "use strict";

    // Some MVC pages render the shared navbar and also load the common script
    // explicitly. Keep one controller/observer per page in that case.
    if (window.__stockMindLanguageBooted) return;
    window.__stockMindLanguageBooted = true;

    const STORAGE_KEY = "stockMindLanguage";
    const supported = new Set(["en", "ar"]);

    const arabic = {
        "Home": "الرئيسية",
        "Categories": "التصنيفات",
        "About": "عن الموقع",
        "Contact us": "تواصل معنا",
        "Login": "تسجيل الدخول",
        "Sign Up": "إنشاء حساب",
        "Notifications": "الإشعارات",
        "All": "الكل",
        "Unread": "غير المقروءة",
        "Mark all as read": "تحديد الكل كمقروء",
        "Enable desktop alerts": "تفعيل تنبيهات سطح المكتب",
        "Shopping cart": "سلة التسوق",
        "Favorites": "المفضلة",
        "My Dashboard": "لوحتي",
        "Store Profile": "ملف المتجر",
        "Edit Profile": "تعديل الملف الشخصي",
        "Messages": "الرسائل",
        "Settings": "الإعدادات",
        "Log Out": "تسجيل الخروج",
        "Close notifications": "إغلاق الإشعارات",
        "Open profile menu": "فتح قائمة الملف الشخصي",
        "Buyer": "مشتري",
        "Seller": "تاجر",
        "Orders": "الطلبات",
        "Your orders": "طلباتك",
        "No orders yet.": "لا توجد طلبات حتى الآن.",
        "Track order": "تتبع الطلب",
        "Order details and feedback": "تفاصيل الطلب والتقييم",
        "View order details": "عرض تفاصيل الطلب",
        "Download PDF": "تنزيل PDF",
        "Search orders...": "ابحث عن الطلبات...",
        "All Orders": "كل الطلبات",
        "Pending": "قيد الانتظار",
        "Processing": "قيد التجهيز",
        "Shipped": "تم الشحن",
        "Delivered": "تم التوصيل",
        "Cancelled": "ملغى",
        "Overview": "نظرة عامة",
        "Users": "المستخدمون",
        "Sellers": "التجار",
        "Product approvals": "مراجعة المنتجات",
        "Feedback": "التقييمات والآراء",
        "Customer contact": "رسائل العملاء",
        "Store reports": "تقارير المتجر",
        "Seller messages": "رسائل التجار",
        "Products": "المنتجات",
        "Review queue": "قائمة المراجعة",
        "Open queue": "فتح القائمة",
        "View orders": "عرض الطلبات",
        "Orders Management": "إدارة الطلبات",
        "Track and manage customer orders": "تتبع وإدارة طلبات العملاء",
        "Approve": "موافقة",
        "Reject": "رفض",
        "Activate": "تفعيل",
        "Suspend": "تعليق",
        "Confirm payment received": "تأكيد استلام الدفعة",
        "Set delivery estimate": "تحديد موعد التوصيل",
        "View details": "عرض التفاصيل",
        "Save delivery estimate": "حفظ موعد التوصيل",
        "Mark shipped": "تحديد كمشحون",
        "Mark delivered": "تحديد كمُسلّم",
        "Close ticket": "إغلاق التذكرة",
        "Apply": "تطبيق",
        "Search users...": "ابحث عن المستخدمين...",
        "Search product, seller, category…": "ابحث عن المنتج أو التاجر أو التصنيف…",
        "Search by subject, message, name, or email": "ابحث بالموضوع أو الرسالة أو الاسم أو البريد",
        "Save changes": "حفظ التغييرات",
        "Save email setup": "حفظ إعداد البريد",
        "Send test email": "إرسال بريد تجريبي",
        "Color theme": "مظهر الموقع",
        "Test connection": "فحص الاتصال",
        "Check server access and sign-in without sending an email.": "تحقّق من الاتصال بالخادم وبيانات الدخول دون إرسال رسالة.",
        "SMTP connection and sign-in succeeded. No message was sent.": "تم الاتصال بخادم البريد وتسجيل الدخول بنجاح. لم يتم إرسال أي رسالة.",
        "Back to marketplace": "العودة إلى المتجر",
        "Back to orders": "العودة إلى الطلبات",
        "Back to cart": "العودة إلى السلة",
        "Checkout": "إتمام الطلب",
        "Delivery information": "بيانات التوصيل",
        "Payment method": "طريقة الدفع",
        "Order summary": "ملخص الطلب",
        "Place order": "تأكيد الطلب",
        "Cash on delivery": "الدفع عند الاستلام",
        "Payment confirmed": "تم تأكيد الدفع",
        "Shipment progress": "حالة الشحنة",
        "Shipment details": "تفاصيل الشحنة",
        "Track your order": "تتبّع طلبك",
        "View shipment updates": "عرض تحديثات الشحنة",
        "System": "حسب الجهاز",
        "Light": "فاتح",
        "Dark": "داكن",
        "Ordered": "تم الطلب",
        "Shipped": "تم الشحن",
        "Delivered": "تم التوصيل",
        "Product": "المنتج",
        "Quantity": "الكمية",
        "Total": "الإجمالي",
        "Actions": "الإجراءات",
        "Dashboard": "لوحة التحكم",
        "Marketplace": "المتجر",
        "StockMind · Verified marketplace": "StockMind · سوق موثوق",
        "Buy surplus and wholesale stock from verified sellers.": "اشترِ فائض المخزون ومنتجات الجملة من تجّار موثّقين.",
        "Compare unit prices and whole lots in one place.": "قارن أسعار الوحدات والدفعات الكاملة في مكان واحد.",
        "AI Tools": "أدوات الذكاء الاصطناعي",
        "Demand forecast": "توقع الطلب",
        "Recommendations": "التوصيات",
        "Inventory": "المخزون",
        "Sales": "المبيعات",
        "Shop smarter": "تسوّق بذكاء",
        "Search products": "ابحث عن المنتجات",
        "Add to cart": "أضف إلى السلة",
        "View product": "عرض المنتج",
        "Product details": "تفاصيل المنتج",
        "Available stock": "المخزون المتاح",
        "Price": "السعر",
        "Seller Center": "مركز التاجر",
        "Add product": "إضافة منتج",
        "Loading...": "جارٍ التحميل...",
        "No products found.": "لم يتم العثور على منتجات.",
        "Forgot your password?": "هل نسيت كلمة المرور؟",
        "Change your password": "تغيير كلمة المرور",
        "Check your email": "تحقق من بريدك الإلكتروني",
        "Email address": "عنوان البريد الإلكتروني",
        "Your account email": "البريد الإلكتروني لحسابك",
        "Send reset link": "إرسال رابط إعادة التعيين",
        "Request a new link": "طلب رابط جديد",
        "Back to login": "العودة إلى تسجيل الدخول",
        "Create a new password": "إنشاء كلمة مرور جديدة",
        "New password": "كلمة المرور الجديدة",
        "Confirm new password": "تأكيد كلمة المرور الجديدة",
        "Update password": "تحديث كلمة المرور",
        "SECURE ACCOUNT": "حساب آمن",
        "Password reset email is temporarily unavailable. Try again later or contact Stock Mind support.": "بريد إعادة تعيين كلمة المرور غير متاح مؤقتًا. حاول مرة أخرى لاحقًا أو تواصل مع دعم Stock Mind.",
        "This reset link is invalid or expired. Request a new link to continue.": "رابط إعادة التعيين غير صالح أو منتهي الصلاحية. اطلب رابطًا جديدًا للمتابعة.",
        "Choose a new password with at least 12 characters.": "اختر كلمة مرور جديدة لا تقل عن 12 حرفًا.",
        "No notifications yet.": "لا توجد إشعارات حتى الآن.",
        "Operations overview": "نظرة عامة على العمليات",
        "Open orders": "فتح الطلبات",
        "Review products": "مراجعة المنتجات",
        "Products to review": "منتجات بانتظار المراجعة",
        "Approved seller products": "منتجات التجار المعتمدة",
        "Feedback to review": "تقييمات بانتظار المراجعة",
        "Recorded orders": "الطلبات المسجلة",
        "Moderation center": "مركز المراجعة",
        "Support and moderation": "الدعم والمراجعة",
        "Subscription payments": "دفعات الاشتراكات",
        "Confirm payment received": "تأكيد استلام الدفعة",
        "Contact inbox": "صندوق رسائل التواصل",
        "Messages": "الرسائل",
        "Refresh": "تحديث",
        "No messages found": "لم يتم العثور على رسائل",
        "Reply by email": "الرد عبر البريد الإلكتروني",
        "Close message": "إغلاق الرسالة",
        "Website visitor": "زائر الموقع",
        "Account role": "نوع الحساب",
        "Select Buyer or Seller": "اختر مشتريًا أو تاجرًا",
        "Full name": "الاسم الكامل",
        "Phone": "رقم الهاتف",
        "Country": "الدولة",
        "City": "المدينة",
        "Street address": "عنوان الشارع",
        "Create account": "إنشاء الحساب",
        "Sign in": "تسجيل الدخول",
        "Complete your account": "أكمل بيانات حسابك",
        "Confirm your account": "تأكيد حسابك",
        "Continue with Google": "المتابعة باستخدام Google",
        "Search": "بحث",
        "Filter": "تصفية",
        "Save": "حفظ",
        "Cancel": "إلغاء",
        "Close": "إغلاق",
        "Next": "التالي",
        "Previous": "السابق",
        "Welcome back!": "مرحبًا بعودتك!",
        "Account created!": "تم إنشاء الحساب!",
        "Your account is ready.": "حسابك جاهز.",
        "Track Your Order": "تتبع طلبك",
        "Order date": "تاريخ الطلب",
        "Estimated delivery": "موعد التوصيل المتوقع",
        "Delivery address": "عنوان التوصيل",
        "Delivery notes": "ملاحظات التوصيل",
        "Full order details": "تفاصيل الطلب كاملة",
        "Credit or debit card": "بطاقة ائتمان أو خصم",
        "PayPal": "PayPal",
        "Continue to PayPal": "المتابعة إلى PayPal",
        "Confirm order": "تأكيد الطلب",
        "Review your order": "راجع طلبك",
        "Your purchase": "مشترياتك",
        "Expected sales": "المبيعات المتوقعة",
        "Coming period": "الفترة القادمة",
        "Demand forecast": "توقع الطلب",
        "Before you buy": "قبل أن تشتري",
        "Purchase recommendation": "توصية الشراء",
        "Do not buy now": "لا تشترِ الآن",
        "Wait for more evidence": "انتظر مزيدًا من البيانات",
        "Buy now": "اشترِ الآن",
        "How much can I sell in the coming period?": "كم يمكنني أن أبيع في الفترة القادمة؟",
        "How can I help you today?": "كيف يمكنني مساعدتك اليوم؟",
        "Ask me anything": "اسألني أي شيء",
        "Find similar products": "ابحث عن منتجات مشابهة",
        "Create an image": "أنشئ صورة",
        "Shopping assistant": "مساعد التسوق",
        "Product name": "اسم المنتج",
        "Category": "التصنيف",
        "Selling price": "سعر البيع",
        "Supplier cost": "تكلفة المورد",
        "Planned quantity": "الكمية المخطط لها",
        "Supplier lead time": "مدة تجهيز المورد",
        "Physical shop": "متجر فعلي",
        "Online store": "متجر إلكتروني",

        // Storefront, footer and warehouse scenes
        "StockMind home": "الصفحة الرئيسية لـ StockMind",
        "Stock Mind home": "الصفحة الرئيسية لـ StockMind",
        "Toggle navigation menu": "فتح وإغلاق قائمة التنقل",
        "Smarter inventory.": "مخزون أذكى.",
        "Stronger business.": "أعمال أقوى.",
        "Forecast demand, manage stock and trade surplus with confidence.": "توقّع الطلب وأدِر مخزونك وبِع الفائض بثقة.",
        "Explore Marketplace": "تصفّح السوق",
        "Get Started": "ابدأ الآن",
        "Smarter inventory. Greater profits. AI-powered decisions for modern merchants.": "مخزون أذكى وأرباح أكبر. قرارات مدعومة بالذكاء الاصطناعي لتجّار اليوم.",
        "Built in Amman, Jordan": "طُوّر في عمّان، الأردن",
        "Contact": "التواصل",
        "Amman, Jordan": "عمّان، الأردن",
        "Company": "الشركة",
        "How It Works": "كيف نعمل",
        "Platform": "المنصّة",
        "Buy Products": "شراء المنتجات",
        "Sell Your Stock": "بِع مخزونك",
        "AI Features": "مزايا الذكاء الاصطناعي",
        "Follow us": "تابعنا",
        "Stay connected on every platform": "تواصل معنا على منصاتك المفضّلة",
        "All rights reserved.": "جميع الحقوق محفوظة.",
        "Privacy Policy": "سياسة الخصوصية",
        "Terms of Service": "شروط الاستخدام",
        "Help": "المساعدة",
        "Skip to categories ↓": "انتقل إلى التصنيفات ↓",
        "Scroll to enter the warehouse": "مرّر للأسفل لدخول المستودع",
        "Warehouse journey": "جولة المستودع",
        "Stock Mind inventory intelligence": "إدارة المخزون الذكية مع StockMind",
        "StockMind / Inventory Intelligence": "StockMind / إدارة المخزون الذكية",
        "Predict demand. Manage smarter. Turn surplus into opportunity.": "توقّع الطلب. أدِر مخزونك بذكاء. حوّل الفائض إلى فرصة.",
        "Explore the Warehouse": "استكشف المستودع",
        "Discover StockMind": "اكتشف StockMind",
        "Start": "البداية",
        "Receiving": "الاستلام",
        "Forecasting": "توقّع الطلب",
        "Stock insights": "تحليل المخزون",
        "The journey begins": "بداية الرحلة",
        "Every product starts with a decision.": "كل منتج يبدأ بقرار.",
        "But not every purchasing decision leads to a sale.": "لكن شراء البضاعة لا يضمن بيعها.",
        "The problem": "التحدّي",
        "More stock.": "مخزون أكبر.",
        "Less certainty.": "وثقة أقل.",
        "Products sit unsold. Storage costs rise. Capital stays trapped on the shelves.": "تتراكم البضاعة، وترتفع تكاليف التخزين، ويبقى رأس المال عالقًا على الرفوف.",
        "Automated sorting": "الفرز الآلي",
        "From scattered boxes": "من صناديق متفرّقة",
        "to organized stock.": "إلى مخزون منظّم.",
        "The robotic arm picks up cartons and places them on the outbound conveyor.": "يلتقط الذراع الآلي الصناديق ويضعها على سير الشحن.",
        "The StockMind solution": "حلول StockMind",
        "From inventory chaos": "من فوضى المخزون",
        "to intelligent decisions.": "إلى قرارات ذكية.",
        "StockMind turns inventory information into actionable business intelligence.": "يحوّل StockMind بيانات مخزونك إلى معلومات تساعدك على اتخاذ القرار.",
        "AI demand forecasting": "توقّع الطلب بالذكاء الاصطناعي",
        "Know what could sell.": "اعرف ما قد يُباع.",
        "Before you buy.": "قبل أن تشتري.",
        "Forecasts informed by location, seasonality, customer behavior and sales patterns.": "توقّعات تراعي الموقع والمواسم وسلوك العملاء وأنماط المبيعات.",
        "Smart recommendations": "توصيات ذكية",
        "Buy with insight.": "اشترِ بناءً على البيانات.",
        "Not just instinct.": "لا على الحدس وحده.",
        "Guidance designed to help reduce overstocking and support more confident decisions.": "إرشادات تساعدك على تقليل تكدّس المخزون واتخاذ قرارات بثقة أكبر.",
        "Inventory intelligence": "إدارة المخزون الذكية",
        "Know what to keep.": "اعرف ما تحتفظ به.",
        "Know what to sell.": "وما تبيعه.",
        "Understand your stock. Unlock better decisions.": "افهم مخزونك لتتخذ قرارات أفضل.",
        "StockMind Marketplace": "سوق StockMind",
        "One seller’s surplus.": "فائض تاجر.",
        "Another seller’s opportunity.": "فرصة لتاجر آخر.",
        "List surplus, discover stock, and connect products with the people who need them.": "اعرض الفائض وتصفّح المخزون المتاح وصِل بمنتجاتك إلى من يحتاجها.",
        "Buy. Sell. Connect.": "اشترِ. بِع. تواصل.",
        "Forecast demand. Optimize stock. Unlock the value of surplus inventory.": "توقّع الطلب، وحسّن إدارة المخزون، واستفد من قيمة البضاعة الفائضة.",
        "Ground floor · Inventory": "الطابق الأرضي · المخزون",
        "Where stock gets stuck": "لماذا تتكدّس البضائع؟",
        "Unsold inventory": "بضائع غير مباعة",
        "Products stay on the shelves longer than expected.": "تبقى المنتجات على الرفوف أكثر من المتوقع.",
        "Storage costs": "تكاليف التخزين",
        "Slow-moving stock uses space you could put to better use.": "يشغل المخزون بطيء الحركة مساحة يمكن استغلالها بشكل أفضل.",
        "Locked capital": "رأس مال مجمّد",
        "Money stays tied up in products that haven’t sold.": "تبقى الأموال مجمّدة في منتجات لم تُبع.",
        "Uncertain demand": "صعوبة توقّع الطلب",
        "Limited sales data makes the next order harder to plan.": "قلّة بيانات المبيعات تصعّب التخطيط للطلبية المقبلة.",
        "Upper floor · Seller tools": "الطابق العلوي · أدوات التاجر",
        "Plan purchases and move surplus": "خطّط لمشترياتك وبِع الفائض",
        "Review cost, expected margin, and store context before ordering.": "راجع التكلفة وهامش الربح المتوقّع وبيانات المتجر قبل الطلب.",
        "AI Recommendations": "توصيات الذكاء الاصطناعي",
        "Review a surplus lot and see suggested next steps.": "راجع دفعة من البضاعة الفائضة واطّلع على الخطوات المقترحة.",
        "Estimate future demand from recent recorded sales.": "قدّر الطلب المقبل بناءً على المبيعات المسجّلة مؤخرًا.",
        "Surplus listings": "عروض الفائض",
        "Offer stock by quantity or as a complete lot.": "اعرض المخزون بالكميّة أو كدفعة كاملة.",
        "Browse by category": "تصفّح حسب التصنيف",
        "Explore Our Categories": "استكشف التصنيفات",
        "Find the right products, discover new opportunities, and manage your inventory smarter with AI.": "اعثر على المنتجات المناسبة واكتشف فرصًا جديدة وأدِر مخزونك بالذكاء الاصطناعي.",
        "Clothing": "الملابس",
        "Shoes": "الأحذية",
        "Cosmetics": "مستحضرات التجميل",
        "Electronics": "الإلكترونيات",
        "Home & Kitchen": "المنزل والمطبخ",
        "Home and Kitchen": "المنزل والمطبخ",
        "Groceries": "البقالة",
        "Office Supplies": "مستلزمات المكتب",
        "Beauty & Personal Care": "الجمال والعناية الشخصية",
        "Accessories": "الإكسسوارات",
        "Sports": "الرياضة",
        "Others": "أخرى",
        "About StockMind": "عن StockMind",
        "Smarter Inventory": "مخزون أذكى",
        "for a Stronger Tomorrow": "لغدٍ أقوى",
        "StockMind is an AI-powered platform designed to help merchants and businesses avoid overstocking, reduce dead stock, and maximize profits. With data-driven insights, we make inventory smarter, faster, and easier.": "تساعد منصّة StockMind التجّار والشركات على تجنّب تكدّس البضائع وتقليل المخزون الراكد وزيادة الأرباح. نستخدم البيانات والذكاء الاصطناعي لتسهيل إدارة مخزونك.",
        "Stock": "المخزون",
        "Market": "السوق",
        "Insights": "التحليلات",
        "Inventory visibility": "متابعة المخزون",
        "Seller-to-buyer connection": "ربط التجّار بالمشترين",
        "Evidence-led decisions": "قرارات مبنية على البيانات",
        "Learn More About Us": "تعرّف علينا أكثر",
        "AI Demand Prediction": "توقّع الطلب بالذكاء الاصطناعي",
        "Know what will sell before you buy.": "اكتشف ما يتوقّع بيعه قبل الشراء.",
        "Location & Time Analysis": "تحليل الموقع والتوقيت",
        "Understand market trends and seasonal demand.": "افهم اتجاهات السوق والطلب الموسمي.",
        "Customer Insights": "تحليل العملاء",
        "Analyze audience behavior and preferences.": "حلّل سلوك العملاء وتفضيلاتهم.",
        "Get the right products at the right time.": "احصل على المنتجات المناسبة في الوقت المناسب.",
        "Simple steps": "خطوات بسيطة",
        "How StockMind works": "كيف يعمل StockMind",
        "From prediction to action — everything you need in one platform.": "من التوقّع إلى التنفيذ، كل ما تحتاجه في منصّة واحدة.",
        "Predict Demand": "توقّع الطلب",
        "Our AI analyzes location, season, customers and past data to predict what will sell.": "نحلّل الموقع والموسم وبيانات العملاء والمبيعات السابقة لتوقّع ما سيُباع.",
        "Get Recommendations": "احصل على توصيات",
        "Receive smart suggestions on what to buy, how much to buy, and when.": "احصل على اقتراحات حول المنتجات والكميّات المناسبة وموعد الشراء.",
        "Manage Existing Stock": "أدِر مخزونك الحالي",
        "Find products at risk of becoming dead stock and get solutions.": "اكتشف المنتجات المعرّضة للركود وتعرّف على الحلول المناسبة.",
        "Grow Your Business": "نمِّ أعمالك",
        "Make better decisions, reduce losses and increase profits.": "اتّخذ قرارات أفضل وقلّل الخسائر وزِد الأرباح.",
        "What merchants say": "آراء التجّار",
        "Merchant and customer feedback appears here after review and approval.": "تظهر آراء التجّار والعملاء هنا بعد مراجعتها والموافقة عليها.",

        // Administration and email settings
        "Administrator navigation": "قائمة الإدارة",
        "Admin console": "لوحة الإدارة",
        "Workspace": "مساحة العمل",
        "Platform configuration": "إعدادات المنصّة",
        "Site settings": "إعدادات الموقع",
        "Review and update the configuration values stored for Stock Mind.": "راجع إعدادات Stock Mind المحفوظة وعدّلها.",
        "configuration value": "إعداد",
        "configuration values": "إعدادات",
        "Configuration overview": "نظرة عامة على الإعدادات",
        "Values are saved individually. Only settings used by an application feature affect that feature.": "يُحفظ كل إعداد على حدة، ويقتصر تأثيره على الميزة التي تستخدمه.",
        "Password reset email": "بريد استعادة كلمة المرور",
        "Configure the site's sender once. Every user can then request a reset link to their own email address.": "اضبط بريد الإرسال للموقع مرة واحدة. بعدها يستطيع كل مستخدم طلب رابط استعادة يصل إلى بريده الشخصي.",
        "Using Gmail?": "هل تستخدم Gmail؟",
        "Use": "استخدم",
        ", port": "، والمنفذ",
        "or": "أو",
        ", SSL/TLS enabled, your full Gmail address as username, and a Google app password.": "، وفعّل SSL/TLS. أدخل عنوان Gmail كاملًا كاسم مستخدم وكلمة مرور تطبيق من Google.",
        "SMTP server": "خادم SMTP",
        "Stock Mind fills in the host for a Gmail sender. For another provider, enter its SMTP hostname.": "يملأ Stock Mind اسم الخادم تلقائيًا لبريد Gmail. لمزوّد آخر، أدخل اسم خادم SMTP الخاص به.",
        "Port": "المنفذ",
        "Gmail can retry on port 465 when the initial connection to 587 times out.": "يمكن إعادة محاولة الاتصال بـ Gmail على المنفذ 465 عند انتهاء مهلة الاتصال بالمنفذ 587.",
        "Sender email": "بريد المرسِل",
        "Users will see this address as the sender.": "سيظهر هذا العنوان للمستخدمين بصفته المرسِل.",
        "SMTP username": "اسم مستخدم SMTP",
        "Usually the sender email address.": "عادةً ما يكون عنوان بريد المرسِل.",
        "SMTP password or app password": "كلمة مرور SMTP أو كلمة مرور التطبيق",
        "Saved securely · leave blank to keep it": "محفوظة بأمان · اترك الحقل فارغًا للاحتفاظ بها",
        "Enter the site's email service password": "أدخل كلمة مرور خدمة البريد الخاصة بالموقع",
        "The password is encrypted before it is stored. It is never displayed after saving.": "تُشفّر كلمة المرور قبل تخزينها ولا تظهر بعد حفظها.",
        "Connection security": "أمان الاتصال",
        "SSL/TLS enabled": "تشفير SSL/TLS مفعّل",
        "SSL/TLS disabled": "تشفير SSL/TLS معطّل",
        "Use SSL/TLS with Gmail. Port 587 uses STARTTLS and port 465 connects with TLS immediately.": "استخدم SSL/TLS مع Gmail. يستخدم المنفذ 587 بروتوكول STARTTLS ويتصل المنفذ 465 مباشرة عبر TLS.",
        "This is a one-time site setup. Users only enter their own email on the recovery page.": "يُضبط الموقع مرة واحدة. يُدخل كل مستخدم بريده فقط في صفحة الاستعادة.",
        "Send a test message to the saved sender inbox.": "أرسل رسالة تجريبية إلى بريد المرسِل المحفوظ.",
        "No configuration values yet": "لا توجد إعدادات بعد",
        "There are no site settings to manage in this environment.": "لا توجد إعدادات للموقع يمكن إدارتها في هذه البيئة.",
        "Editable site settings": "إعدادات الموقع القابلة للتعديل",
        "Demo currency": "عملة العرض التجريبي",
        "Maintenance flag": "وضع الصيانة",
        "Currency code used by demo storefront data.": "رمز العملة المستخدم في بيانات المتجر التجريبية.",
        "Stored platform maintenance value.": "القيمة المحفوظة لوضع صيانة المنصّة.",
        "Configuration value saved in the site settings store.": "قيمة محفوظة ضمن إعدادات الموقع.",
        "Setting key": "مفتاح الإعداد",
        "Current value": "القيمة الحالية",
        "Enabled": "مفعّل",
        "Disabled": "معطّل",
        "You can update this value and save it independently.": "يمكنك تعديل هذه القيمة وحفظها بشكل مستقل.",
        "Changes are recorded with your administrator account.": "تُسجّل التغييرات باسم حسابك الإداري.",
        "email smtp port": "منفذ خادم البريد",
        "email smtp host": "خادم البريد الصادر",
        "email smtp username": "اسم مستخدم خادم البريد",
        "email smtp from": "عنوان بريد المرسِل",
        "email smtp ssl": "تشفير اتصال البريد",
        "Email settings saved. Use Send test email to verify delivery.": "حُفظت إعدادات البريد. استخدم «إرسال بريد تجريبي» للتحقق من وصول الرسائل.",
        "The mail server accepted the test message. Check the sender inbox and spam folder.": "قبل خادم البريد الرسالة التجريبية. تحقّق من البريد الوارد والرسائل غير المرغوب فيها لدى المرسِل.",
        "The mail server rejected the SMTP sign-in. Check the username and app password.": "رفض خادم البريد تسجيل الدخول. تحقّق من اسم المستخدم وكلمة مرور التطبيق.",
        "Stock Mind could not establish an encrypted connection to the mail server. Check TLS and the network on the computer running Stock Mind.": "تعذّر إنشاء اتصال مشفّر بخادم البريد. تحقّق من إعدادات TLS واتصال الجهاز الذي يشغّل الموقع بالشبكة.",
        "The mail server could not accept the test message. Check the SMTP host, port, TLS, and sender address.": "تعذّر على خادم البريد قبول الرسالة التجريبية. تحقّق من الخادم والمنفذ والتشفير وعنوان المرسِل.",
        "The SMTP server did not respond in time. Check the host, port, and network connection.": "انتهت مهلة استجابة خادم البريد. تحقّق من الخادم والمنفذ واتصال الشبكة.",

        // Shipment tracking, receipt and buyer actions
        "Follow your shipment from confirmation to delivery.": "تابع شحنتك من تأكيد الطلب حتى وصولها إليك.",
        "Order tracking": "تتبّع الطلب",
        "Stay updated with your delivery status.": "تابع آخر مستجدات التوصيل.",
        "Your order is now being prepared. We’ll update this timeline as it moves.": "يجري الآن تجهيز طلبك. ستتحدّث مراحل التتبّع مع تقدّم الشحنة.",
        "Your order is being processed. The delivery estimate will appear here after the admin confirms it.": "نعمل على تجهيز طلبك. سيظهر موعد التوصيل المتوقع هنا بعد تأكيده من الإدارة.",
        "Shipment stages": "مراحل الشحنة",
        "Order number": "رقم الطلب",
        "Tracking number": "رقم التتبّع",
        "Awaiting confirmation": "بانتظار التأكيد",
        "Awaiting delivery estimate": "بانتظار تحديد موعد التوصيل",
        "Assigned when shipped": "يُحدّد عند الشحن",
        "Loading": "جارٍ التحميل",
        "Did your shipment arrive?": "هل وصلتك الشحنة؟",
        "Confirm receipt to mark the delivery complete.": "أكّد الاستلام لإتمام التوصيل.",
        "Confirm receipt": "تأكيد الاستلام",
        "How was your experience?": "كيف كانت تجربتك؟",
        "Rate your order or leave a review.": "قيّم طلبك أو اكتب رأيك.",
        "Your feedback has been saved.": "تم حفظ تقييمك.",
        "Quick rating": "تقييم سريع",
        "How was your order?": "كيف كانت تجربتك مع الطلب؟",
        "Choose a star rating and tell us about your delivery.": "اختر عدد النجوم وأخبرنا عن تجربة التوصيل.",
        "Your feedback was approved and is on the homepage.": "تم اعتماد تقييمك ونشره على الصفحة الرئيسية.",
        "Your feedback was reviewed.": "تمت مراجعة تقييمك.",
        "Your feedback is waiting for admin approval.": "تقييمك بانتظار موافقة الإدارة.",
        "Rate your delivered order": "قيّم طلبك بعد الاستلام",
        "Leave feedback": "أضف تقييمًا",
        "View feedback": "عرض التقييم",
        "Recorded shipment events": "سجلّ الشحنة",
        "Order activity": "سجلّ الطلب",
        "Shipment updates": "تحديثات الشحنة",
        "Your order activity will appear here as its status changes.": "ستظهر تحديثات الطلب هنا عند تغيّر حالته.",
        "Continue shopping": "متابعة التسوّق",
        "Order received": "تم استلام الطلب",
        "Shipment dispatched": "غادرت الشحنة المستودع",
        "Shipment delivered": "تم تسليم الشحنة",
        "Test delivery scheduled for one minute.": "تمت جدولة التوصيل التجريبي خلال دقيقة واحدة.",
        "Test shipment delivered.": "تم تسليم الشحنة التجريبية.",
        "Delivered on": "تاريخ التوصيل",
        "Your order is on the way.": "طلبك في الطريق إليك.",
        "Your shipment has been delivered.": "تم تسليم شحنتك.",
        "Your order is being prepared. We’ll notify you when it ships.": "يجري تجهيز الطلب. سنخبرك عند شحنه.",
        "Order not found": "لم يتم العثور على الطلب",
        "Unavailable": "غير متاح",
        "This order was cancelled. Contact the seller if you need help.": "تم إلغاء الطلب. تواصل مع التاجر إذا احتجت للمساعدة.",
        "Back to order confirmation": "العودة إلى تأكيد الطلب",
        "We couldn’t find this order in the current browser. Open the notification or order confirmation again.": "تعذّر العثور على الطلب في هذا المتصفّح. أعد فتح الإشعار أو تأكيد الطلب.",
        "Cart": "السلة",
        "Order details": "تفاصيل الطلب",
        "Delivery information and payment method": "بيانات التوصيل وطريقة الدفع",
        "Protected checkout": "دفع آمن",
        "PayPal or cash on delivery": "PayPal أو الدفع عند الاستلام",
        "Checkout steps": "خطوات إتمام الطلب",
        "Items selected": "تم اختيار المنتجات",
        "Delivery & payment": "التوصيل والدفع",
        "Enter your details": "أدخل بياناتك",
        "Confirmation": "التأكيد",
        "We’ll use these details for this order.": "سنستخدم هذه البيانات لهذا الطلب.",
        "Enter your full name": "أدخل اسمك الكامل",
        "Phone number": "رقم الهاتف",
        "Use 8–15 digits, including your country code.": "أدخل من 8 إلى 15 رقمًا بما فيها رمز الدولة.",
        "Street, building, floor or apartment": "الشارع والمبنى والطابق أو الشقّة",
        "Choose a country": "اختر الدولة",
        "Jordan": "الأردن",
        "Saudi Arabia": "السعودية",
        "United Arab Emirates": "الإمارات العربية المتحدة",
        "Other": "أخرى",
        "Optional": "اختياري",
        "Gate code or helpful delivery instructions": "رمز البوابة أو إرشادات مفيدة للتوصيل",
        "Choose how you’d like to complete this order.": "اختر طريقة الدفع المناسبة لإتمام الطلب.",
        "Pay for your order when it is delivered": "ادفع عند استلام طلبك",
        "I confirm the order details and understand PayPal will process the payment securely.": "أؤكد تفاصيل الطلب وأوافق على معالجة الدفع بأمان عبر PayPal.",
        "I confirm the order details and want to place this order.": "أؤكد صحة التفاصيل وأرغب في إتمام هذا الطلب.",
        "Check the confirmation box above to enable PayPal.": "حدّد مربّع التأكيد أعلاه لتفعيل الدفع عبر PayPal.",
        "Your delivery details are saved with your order.": "تُحفظ معلومات التوصيل مع الطلب.",
        "Your cart is empty.": "سلّة التسوّق فارغة.",
        "Browse products": "تصفّح المنتجات",
        "Items": "المنتجات",
        "Subtotal": "المجموع الفرعي",
        "Delivery": "التوصيل",
        "Confirmed by seller": "يؤكّده التاجر",
        "Estimated total": "الإجمالي المتوقع",
        "Delivery charges, if any, are confirmed by the seller before fulfillment.": "يؤكّد التاجر رسوم التوصيل، إن وُجدت، قبل تنفيذ الطلب.",
        "✓ You’ll receive an in-site order update after checkout.": "✓ سيصلك إشعار داخل الموقع بعد إتمام الطلب.",
        "You’ll receive an in-site order update after checkout.": "سيصلك إشعار داخل الموقع بعد إتمام الطلب.",

        // Accounts, cart and market
        "What our users say": "آراء مستخدمينا",
        "What merchants": "ماذا يقول",
        "say": "التجّار؟",
        "Welcome Back": "أهلًا بعودتك",
        "Login to your StockMind account.": "سجّل الدخول إلى حسابك في StockMind.",
        "Password": "كلمة المرور",
        "User": "المستخدم",
        "Main navigation": "القائمة الرئيسية",
        "Filter notifications": "تصفية الإشعارات",
        "My Favorites ❤️": "مفضّلتي ❤️",
        "Products you saved for later.": "المنتجات التي حفظتها لوقت لاحق.",
        "No favorite products yet ❤️": "لم تضف منتجات إلى المفضّلة بعد ❤️",
        "Save products you love and they will appear here.": "احفظ المنتجات التي تعجبك لتظهر هنا.",
        "Remove from favorites": "إزالة من المفضّلة",
        "Add to favorites": "إضافة إلى المفضّلة",
        "Back to home": "العودة للرئيسية",
        "FRAGILE": "قابل للكسر",
        "AI INVENTORY": "المخزون الذكي",
        "Choose Buyer or Seller. Admin accounts can sign in without selecting a role.": "اختر مشتريًا أو تاجرًا. يمكن للمسؤول تسجيل الدخول دون اختيار دور.",
        "Sell products": "بِع المنتجات",
        "Email": "البريد الإلكتروني",
        "Forgot password?": "نسيت كلمة المرور؟",
        "New here?": "جديد هنا؟",
        "Create an account": "أنشئ حسابًا",
        "Skip intro": "تخطّي المقدمة",
        "Taking you to your dashboard...": "جارٍ تحويلك إلى لوحة التحكم...",
        "Choose your account role": "اختر نوع الحساب",
        "Show password": "إظهار كلمة المرور",
        "Hide password": "إخفاء كلمة المرور",
        "Replay intro": "إعادة العرض",
        "Join Stock Mind Marketplace": "انضمّ إلى سوق Stock Mind",
        "Upload photo": "رفع صورة",
        "Phone Number (+962 7X XXX XXXX)": "رقم الهاتف ‎(+962 7X XXX XXXX)",
        "Address (Street, Building, Area)": "العنوان (الشارع، المبنى، المنطقة)",
        "Use 6+ characters": "استخدم 6 أحرف على الأقل",
        "Confirm Password": "تأكيد كلمة المرور",
        "Account Type": "نوع الحساب",
        "Already have an account?": "لديك حساب بالفعل؟",
        "Taking you to login...": "جارٍ تحويلك لتسجيل الدخول...",
        "Request a secure link at your account email to choose a new password.": "اطلب رابطًا آمنًا عبر بريد حسابك لاختيار كلمة مرور جديدة.",
        "Enter the email linked to your account. If it matches an active account, we’ll send a link to reset your password.": "أدخل البريد الإلكتروني المرتبط بحسابك. إذا طابق حسابًا نشطًا، سنرسل رابطًا لإعادة تعيين كلمة المرور.",
        "We sent a reset link to your account email. Check your inbox or spam folder. The link expires after 30 minutes.": "أرسلنا رابط الاستعادة إلى بريد حسابك. تحقّق من البريد الوارد والرسائل غير المرغوب فيها. تنتهي صلاحية الرابط بعد 30 دقيقة.",
        "If the address matches an active account, look for a reset link in your inbox or spam folder. The link expires after 30 minutes.": "إذا كان البريد مرتبطًا بحساب نشط، فتحقّق من البريد الوارد والرسائل غير المرغوب فيها. تنتهي صلاحية الرابط بعد 30 دقيقة.",
        "Set a new password": "تعيين كلمة مرور جديدة",
        "Review your cart": "راجع سلّتك",
        "Check your items and quantities before checkout.": "تحقّق من المنتجات والكميّات قبل إتمام الطلب.",
        "Your items": "منتجاتك",
        "Remove": "إزالة",
        "Your cart is empty": "سلّتك فارغة",
        "Discover products from our marketplace and build your wholesale order.": "تصفّح منتجات السوق وجهّز طلب الجملة.",
        "Explore products": "استكشف المنتجات",
        "Products subtotal": "مجموع المنتجات",
        "Shipping": "الشحن",
        "Calculated later": "تُحسب لاحقًا",
        "Shipping costs and final pricing will be confirmed before the order is placed.": "سيتم تأكيد تكاليف الشحن والسعر النهائي قبل إتمام الطلب.",
        "Sign in to check out": "سجّل الدخول لإتمام الطلب",
        "Log in or create a buyer account to place your order.": "سجّل الدخول أو أنشئ حساب مشتري لإتمام الطلب.",
        "Log in": "تسجيل الدخول",
        "Proceed to checkout": "متابعة إتمام الطلب",
        "Decrease quantity": "تقليل الكمية",
        "Increase quantity": "زيادة الكمية",
        "Buyer reviews": "تقييمات المشترين",
        "No published reviews yet.": "لا توجد تقييمات منشورة بعد.",
        "Complete lots": "الدفعات الكاملة",
        "Quantity in units": "الكمية بالوحدات",
        "This listing does not have enough stock for the minimum order.": "المخزون الحالي لا يكفي للحد الأدنى للطلب.",
        "This quantity is no longer available.": "هذه الكمية لم تعد متوفّرة.",
        "Could not add this item. Please try again.": "تعذّرت إضافة المنتج. حاول مرة أخرى.",
        "View cart": "عرض السلة",
        "Order now": "اطلب الآن",
        "No favorites yet.": "لا توجد منتجات في المفضّلة بعد.",
        "New": "جديد",
        "Used": "مستعمل",
        "Breadcrumb": "مسار التنقل",
        "Secure checkout": "دفع آمن",
        "Name on card": "الاسم على البطاقة",
        "Name as shown on card": "الاسم كما يظهر على البطاقة",
        "Card number": "رقم البطاقة",
        "Expiry date": "تاريخ الانتهاء",
        "Security code": "رمز الأمان",
        "PayPal will appear here after the site owner adds valid Sandbox credentials.": "سيظهر PayPal بعد إعداد حساب الاختبار من قِبل صاحب الموقع.",
        "PayPal unavailable": "الدفع عبر PayPal غير متاح",
        "Browse stock by category and compare unit prices and whole lots.": "تصفّح المخزون حسب التصنيف وقارن أسعار الوحدات والدفعات الكاملة.",
        "No products found": "لم يتم العثور على منتجات",
        "Try another search or clear the filters to see more offers.": "جرّب بحثًا آخر أو أزل عوامل التصفية لرؤية مزيد من العروض.",
        "Search products or sellers": "ابحث عن منتج أو تاجر",
        "Shop by category": "تسوّق حسب التصنيف",
        "All products": "كل المنتجات",
        "Clear all": "مسح الكل",
        "products": "منتجات",
        "Home & Living": "المنزل والمعيشة",
        "Books": "الكتب",
        "Toys & Baby": "الألعاب ومستلزمات الأطفال",
        "Bags & Accessories": "الحقائب والإكسسوارات",
        "Selling method": "طريقة البيع",
        "All offers": "كل العروض",
        "Per unit": "بالوحدة",
        "Price per unit (JOD)": "سعر الوحدة (د.أ)",
        "Minimum price": "أقل سعر",
        "Maximum price": "أعلى سعر",
        "4.5 & up": "4.5 فأعلى",
        "4.0 & up": "4.0 فأعلى",
        "Units per lot": "عدد الوحدات في الدفعة",
        "unit in stock": "وحدة متوفّرة",
        "units in stock": "وحدة متوفّرة",
        "lot in stock": "دفعة متوفّرة",
        "lots in stock": "دفعة متوفّرة",
        "unit": "وحدة",
        "lot": "دفعة",
        "Active filters": "الفلاتر المطبّقة",
        "Remove filter": "إزالة الفلتر",
        "Save to favorites": "حفظ في المفضّلة",
        "Sign in to save to favorites": "سجّل الدخول للحفظ في المفضّلة",
        "Could not update favorites. Please try again.": "تعذّر تحديث المفضّلة. حاول مرة أخرى.",
        "Adding…": "جارٍ الإضافة…",
        "Added ✓": "تمت الإضافة ✓",
        "Added to cart": "تمت الإضافة إلى السلة",
        "Cart updated": "تم تحديث السلة",
        "Removed from cart": "تمت الإزالة من السلة",
        "Could not update your cart. Please refresh and try again.": "تعذّر تحديث السلة. حدّث الصفحة وحاول مرة أخرى.",
        "Previous page": "الصفحة السابقة",
        "Next page": "الصفحة التالية",
        "Pagination": "صفحات النتائج",
        "Marketplace services": "خدمات السوق",
        "By quantity": "حسب الكمية",
        "Whole lot": "الدفعة كاملة",
        "Max price (JOD)": "أعلى سعر (د.أ)",
        "Min. available units": "أقل عدد من الوحدات المتوفّرة",
        "Minimum": "الحد الأدنى",
        "Maximum": "الحد الأعلى",
        "Any rating": "أي تقييم",
        "Any location": "أي موقع",
        "Apply filters": "تطبيق عوامل التصفية",
        "Seller hasn't added a product description yet.": "لم يضف التاجر وصفًا لهذا المنتج بعد.",
        "Sample catalog photo": "صورة توضيحية للكتالوج",
        "Verified seller": "تاجر موثّق",
        "Seller rating": "تقييم التاجر",
        "Seller location": "موقع التاجر",
        "Lowest unit price": "أقل سعر للوحدة",
        "Highest unit price": "أعلى سعر للوحدة",
        "Sort by": "ترتيب حسب",
        "Recommended": "المقترحة",
        "Price: Low to high": "السعر من الأقل إلى الأعلى",
        "Price: High to low": "السعر من الأعلى إلى الأقل",
        "Name": "الاسم",
        "Trends": "الرائج",
        "Filters": "الفلاتر",
        "Every seller is reviewed": "تتم مراجعة كل تاجر",
        "Delivery tracking": "تتبّع التوصيل",
        "Follow your order": "تابع طلبك",
        "Payment options": "خيارات الدفع",
        "PayPal or cash on delivery": "PayPal أو الدفع عند الاستلام",
        "Before you buy": "قبل أن تشتري",
        "Ask StockMind AI": "اسأل StockMind AI",
        "Subcategory": "التصنيف الفرعي",
        "Skincare": "العناية بالبشرة",
        "Makeup": "المكياج",
        "Haircare": "العناية بالشعر",
        "Back to Products": "العودة إلى المنتجات",
        "Home → Categories": "الرئيسية ← التصنيفات",
        "Marketplace pick": "مختارات السوق",
        "Review the price, available stock, and order size before adding this item to your cart.": "راجع السعر والمخزون المتاح وحجم الطلب قبل إضافة المنتج إلى سلّتك.",
        "Wholesale Product": "منتج بالجملة",
        "Minimum order:": "الحد الأدنى للطلب",
        "● Available stock:": "● المخزون المتاح",
        "units": "وحدات",
        "Unit Price": "سعر الوحدة",
        "/ unit": "/ للوحدة",
        "Total Price": "السعر الإجمالي",
        "🛒 Add to Cart": "🛒 أضف إلى السلّة",
        "Details": "التفاصيل",
        "Brand": "العلامة التجارية",
        "Minimum Order": "الحد الأدنى للطلب",
        "Product categories": "تصنيفات المنتجات",
        "Any": "الكل",
        "Buy Entire Lot": "شراء الدفعة كاملة",
        "Complete lot": "الدفعة كاملة",
        "Entire lot only": "الدفعة كاملة فقط",
        "Lot Total": "سعر الدفعة",
        "No products match": "لا توجد منتجات مطابقة",
        "No approved products yet": "لا توجد منتجات معتمدة بعد",
        "Try another category or adjust your filters.": "جرّب تصنيفًا آخر أو غيّر خيارات التصفية.",
        "Products appear here after admin approval.": "تظهر المنتجات هنا بعد موافقة الإدارة.",
        "Show all products": "عرض كل المنتجات",
        "Out of stock": "نفد المخزون",
        "Sold out": "نفدت الكمية",
        "Available": "متاح",
        "In stock": "متوفّر",

        // Management, moderation and order administration
        "Admin workspace": "مساحة الإدارة",
        "Administrator": "المسؤول",
        "Admin overview": "نظرة عامة للإدارة",
        "One clear view of what needs attention across Stock Mind.": "تابع ما يحتاج إلى اهتمامك في Stock Mind من مكان واحد.",
        "Live from the existing database": "بيانات مباشرة من قاعدة البيانات",
        "Revenue & marketplace health": "الإيرادات وأداء السوق",
        "Open store analytics": "عرض تحليلات المتجر",
        "Users · sellers · buyers": "المستخدمون · التجّار · المشترون",
        "Stores · approved · pending": "المتاجر · المعتمدة · قيد المراجعة",
        "Active products · inventory": "المنتجات النشطة · المخزون",
        "Paid store orders · units sold": "الطلبات المدفوعة · الوحدات المباعة",
        "Net marketplace sales": "صافي مبيعات السوق",
        "Product sales with recorded paid commission entries": "مبيعات المنتجات المسجّلة في سجلّ العمولات المدفوعة",
        "Commission earned · 30%": "العمولة المكتسبة · 30٪",
        "Commission outstanding · collected": "العمولات المستحقّة · المحصّلة",
        "AI subscription revenue": "إيرادات اشتراكات الذكاء الاصطناعي",
        "Platform revenue earned · collected": "إيرادات المنصّة المكتسبة · المحصّلة",
        "Unread seller messages": "رسائل التجّار غير المقروءة",
        "Open communication center": "فتح مركز التواصل",
        "Seller submissions": "طلبات التجّار",
        "Products awaiting approval": "المنتجات بانتظار الموافقة",
        "All submitted products have been reviewed.": "تمت مراجعة جميع المنتجات المقدّمة.",
        "Customer voice": "آراء العملاء",
        "Feedback awaiting review": "التقييمات بانتظار المراجعة",
        "No feedback is waiting for review.": "لا توجد تقييمات بانتظار المراجعة.",
        "Marketplace activity": "نشاط السوق",
        "Recent orders": "أحدث الطلبات",
        "Order": "الطلب",
        "No orders have been recorded in this browser.": "لا توجد طلبات مسجّلة في هذا المتصفّح.",
        "Marketplace operations": "عمليات السوق",
        "Financial overview": "الملخّص المالي",
        "User Management": "إدارة المستخدمين",
        "Users Management": "إدارة المستخدمين",
        "Manage buyers and sellers accounts": "إدارة حسابات المشترين والتجّار",
        "All users": "جميع المستخدمين",
        "Buyers": "المشترون",
        "Active": "نشط",
        "Suspended": "موقوف",
        "Active users": "المستخدمون النشطون",
        "Users list": "قائمة المستخدمين",
        "Account": "الحساب",
        "Role": "الدور",
        "Account status": "حالة الحساب",
        "Seller verification": "توثيق التاجر",
        "Search users": "البحث عن مستخدمين",
        "Filter users": "تصفية المستخدمين",
        "Seller Management": "إدارة التجّار",
        "Manage sellers, stores and approvals": "إدارة التجّار والمتاجر والموافقات",
        "All sellers": "جميع التجّار",
        "Approved": "معتمد",
        "Total sellers": "إجمالي التجّار",
        "Verified sellers": "التجّار الموثّقون",
        "Pending approval": "بانتظار الموافقة",
        "Needs review": "يحتاج إلى مراجعة",
        "Store": "المتجر",
        "Owner": "المالك",
        "Search sellers...": "ابحث عن تاجر...",
        "Blocked": "محظور",
        "Total users": "إجمالي المستخدمين",
        "New this month": "الجدد هذا الشهر",
        "Blocked users": "المستخدمون المحظورون",
        "+ Add User": "+ إضافة مستخدم",
        "Joined": "تاريخ الانضمام",
        "Sellers list": "قائمة التجّار",
        "Location": "الموقع",
        "Verification": "التوثيق",
        "Search sellers": "البحث عن التجّار",
        "Filter sellers": "تصفية التجّار",
        "Trust & quality control": "الثقة وضبط الجودة",
        "Manage feedback and support requests.": "إدارة التقييمات وطلبات الدعم.",
        "Support tickets": "طلبات الدعم",
        "Order and site feedback": "تقييمات الطلبات والموقع",
        "View delivered order": "عرض الطلب الذي تم تسليمه",
        "Product reviews": "تقييمات المنتجات",
        "Review seller products and customer feedback before they become public.": "راجع منتجات التجّار وتقييمات العملاء قبل نشرها.",
        "Products waiting": "منتجات بانتظار المراجعة",
        "Approved products": "المنتجات المعتمدة",
        "Feedback waiting": "تقييمات قيد المراجعة",
        "Public feedback": "التقييمات المنشورة",
        "AI Recommendations demo": "تجربة توصيات الذكاء الاصطناعي",
        "Add four example products, two confirmed bundles and simulated sales to an approved store.": "أضف أربعة منتجات تجريبية وحزمتين مؤكّدتين ومبيعات محاكاة إلى متجر معتمد.",
        "Seller store": "متجر التاجر",
        "Choose a store": "اختر متجرًا",
        "Load and approve demo products": "تحميل المنتجات التجريبية واعتمادها",
        "Submitted for approval": "بانتظار الموافقة",
        "Pending items stay private until you approve them.": "تظل المنتجات المعلّقة مخفية حتى توافق عليها.",
        "Filter product approval status": "تصفية المنتجات حسب حالة الموافقة",
        "Waiting for review": "بانتظار المراجعة",
        "Rejected": "مرفوض",
        "Seller / Store": "التاجر / المتجر",
        "Offer": "العرض",
        "Submitted": "تاريخ التقديم",
        "Review status": "حالة المراجعة",
        "Decision": "القرار",
        "Reason for rejection": "سبب الرفض",
        "Nothing to review here": "لا توجد طلبات للمراجعة",
        "New seller submissions will appear in this queue.": "ستظهر طلبات التجّار الجديدة في هذه القائمة.",
        "Search feedback": "البحث في التقييمات",
        "Filter feedback status": "تصفية حسب حالة التقييم",
        "All feedback": "جميع التقييمات",
        "No feedback to review": "لا توجد تقييمات للمراجعة",
        "Order and website feedback will appear here when submitted.": "ستظهر تقييمات الطلبات والموقع هنا عند إرسالها.",
        "Moderation totals": "إحصاءات المراجعة",
        "Moderation type": "نوع المراجعة",
        "Search feedback, author, topic…": "ابحث في التقييمات أو اسم الكاتب أو الموضوع…",
        "Order operations": "إدارة الطلبات",
        "Total orders": "إجمالي الطلبات",
        "Need action": "يتطلب إجراءً",
        "On delivery": "قيد التوصيل",
        "In progress": "قيد التنفيذ",
        "Completed": "مكتمل",
        "Order ID": "رقم الطلب",
        "Amount": "المبلغ",
        "Date": "التاريخ",
        "Status": "الحالة",
        "The delivery estimate will appear after the admin confirms it.": "سيظهر موعد التوصيل بعد تأكيده من الإدارة.",
        "Payment": "الدفع",
        "Confirm cash received": "تأكيد استلام المبلغ نقدًا",
        "Choose the delivery window. The customer's tracking page updates after you save.": "اختر فترة التوصيل. ستتحدّث صفحة التتبّع لدى العميل بعد الحفظ.",
        "Delivery within": "التوصيل خلال",
        "Select delivery window": "اختر فترة التوصيل",
        "1 minute (test) · automatically marks as delivered": "دقيقة واحدة (تجربة) · تأكيد التسليم تلقائيًا",
        "Review": "مراجعة",
        "Write a review": "كتابة تقييم",
        "Shipment tracking": "تتبّع الشحنة",
        "Shipment information is pending.": "بانتظار بيانات الشحنة.",
        "Update delivery estimate": "تعديل موعد التوصيل",
        "Paid": "مدفوع",
        "Unpaid": "غير مدفوع",
        "Awaiting estimate": "بانتظار الموعد",
        "The delivery estimate was saved and shared with the customer.": "حُفظ موعد التوصيل وأُرسل إلى العميل.",

        // Account access and provider setup
        "Back to settings": "العودة إلى الإعدادات",
        "Passwords do not match.": "كلمتا المرور غير متطابقتين.",
        "Show passwords": "إظهار كلمتَي المرور",
        "Checking email delivery…": "جارٍ التحقق من خدمة البريد…",
        "Login as Buyer": "تسجيل الدخول كمشتري",
        "Login as Seller": "تسجيل الدخول كتاجر",
        "Your password has been updated. Sign in using your new password.": "تم تحديث كلمة المرور. سجّل الدخول باستخدام كلمة المرور الجديدة.",
        "Google sign-in is currently unavailable.": "تسجيل الدخول باستخدام Google غير متاح حاليًا.",
        "Google sign-in is unavailable right now. You can sign in with your Stock Mind password.": "تسجيل الدخول باستخدام Google غير متاح حاليًا. يمكنك تسجيل الدخول بكلمة مرور Stock Mind.",
        "Google could not verify access to this Stock Mind account. Try again with its Google account or use your Stock Mind password.": "تعذّر التحقّق من حسابك. حاول مجددًا باستخدام حساب Google المرتبط به أو استخدم كلمة مرور Stock Mind.",
        "Choose Buyer or Seller to sign in. Admin accounts can continue without a role selection.": "اختر مشتري أو تاجر لتسجيل الدخول. يمكن للمشرفين المتابعة دون اختيار نوع الحساب.",
        "This account cannot sign in with the selected role. Choose the role assigned to this account.": "نوع الحساب الذي اخترته غير مطابق. اختر نوع حسابك المسجّل.",
        "The email or password is invalid.": "البريد الإلكتروني أو كلمة المرور غير صحيحة.",
        "Sign in with Google": "تسجيل الدخول باستخدام Google",
        "Verify with Google": "التحقّق باستخدام Google",
        "VERIFIED GOOGLE ACCOUNT": "حساب Google موثّق",
        "Sign in to Stock Mind": "تسجيل الدخول إلى Stock Mind",
        "Buyer account": "حساب مشتري",
        "Seller account": "حساب تاجر",
        "Stock Mind Admin": "إدارة Stock Mind",
        "Use your Gmail address with SSL/TLS on port 465 or 587.": "استخدم عنوان Gmail مع تشفير SSL/TLS على المنفذ 465 أو 587.",
        "Create a Google app password": "أنشئ كلمة مرور تطبيق من Google",
        "Enter the 16-character app password below and save before testing.": "أدخل كلمة مرور التطبيق المكوّنة من 16 حرفًا، ثم احفظ الإعدادات قبل الاختبار.",
        "Gmail switches ports if the first connection times out.": "يستخدم Gmail المنفذ الآخر إذا انتهت مهلة الاتصال الأول.",
        "Buyers and sellers can use their verified Google account to sign in or reset their password.": "يمكن للمشترين والتجّار استخدام حساب Google الموثّق لتسجيل الدخول أو إعادة تعيين كلمة المرور.",
        "Google web client configured.": "تم إعداد تطبيق Google للموقع.",
        "Google sign-in needs a Web application client from Google Cloud.": "لتفعيل تسجيل الدخول عبر Google، أنشئ عميلًا من نوع تطبيق ويب في Google Cloud.",
        "Authorized redirect URI": "رابط إعادة التوجيه المعتمد",
        "Google OAuth client JSON": "ملف JSON الخاص بتطبيق Google",
        "Choose Web application, add the redirect URI above and download the JSON file. The keys are encrypted on this computer.": "اختر تطبيق ويب، وأضف رابط إعادة التوجيه أعلاه ثم نزّل ملف JSON. تُحفظ المفاتيح مشفّرة على هذا الجهاز.",
        "Open Google Cloud": "فتح Google Cloud",
        "Import Google client": "استيراد ملف Google",
        "Web client saved. Stop and restart Stock Mind in Visual Studio to activate Google sign-in.": "حُفظت إعدادات التطبيق. أوقف الموقع ثم أعد تشغيله في Visual Studio لتفعيل تسجيل الدخول عبر Google.",
        "Choose the original JSON file for a Google Web application client.": "اختر ملف JSON الأصلي لتطبيق ويب من Google.",
        "Add the exact redirect URI shown here in Google Cloud and download the JSON file again.": "أضف رابط إعادة التوجيه الظاهر هنا إلى Google Cloud كما هو، ثم نزّل ملف JSON مجددًا.",
        "Stock Mind could not save the Google configuration on this computer.": "تعذّر حفظ إعدادات Google على هذا الجهاز.",
        "Could not connect to the mail server. Check the SMTP host, port and network.": "تعذّر الاتصال بخادم البريد. تحقّق من اسم الخادم والمنفذ والشبكة.",
        "The mail server closed the SMTP connection. Check the port and TLS settings.": "أغلق خادم البريد الاتصال. تحقّق من المنفذ وإعدادات التشفير.",
        "No data available": "لا توجد بيانات متاحة"
    };

    function getLanguage() {
        try {
            const saved = localStorage.getItem(STORAGE_KEY);
            return supported.has(saved) ? saved : "en";
        } catch {
            return "en";
        }
    }

    // Each value keeps its last rendered text. If a live region, a scene or a
    // validation message changes, the new text becomes the source for English.
    const originals = new WeakMap();
    const normalize = text => text.trim().replace(/\s+/g, " ").replace(/’/g, "'").toLowerCase();
    const translations = new Map(Object.entries(arabic).map(([key, value]) => [normalize(key), value]));
    const excluded = 'script,style,code,pre,svg,noscript,[data-language-ignore],[data-language-control],[translate="no"],[contenteditable]:not([contenteditable="false"]),[data-language-toggle],.admin-brand-name,.navbar-logo,.sm-footer__logo,.recovery-brand';
    const attributes = ["aria-label", "placeholder", "title", "alt"];

    function duration(value) {
        if (value === "1 minute (test)") return "دقيقة واحدة (تجربة)";
        const count = parseInt(value, 10);
        return count === 1 ? "يوم واحد" : count === 2 ? "يومين" : count + " أيام";
    }

    const dateNames = {
        Sunday: "الأحد", Monday: "الاثنين", Tuesday: "الثلاثاء", Wednesday: "الأربعاء",
        Thursday: "الخميس", Friday: "الجمعة", Saturday: "السبت",
        Sun: "الأحد", Mon: "الاثنين", Tue: "الثلاثاء", Wed: "الأربعاء", Thu: "الخميس", Fri: "الجمعة", Sat: "السبت",
        Jan: "يناير", Feb: "فبراير", Mar: "مارس", Apr: "أبريل", May: "مايو", Jun: "يونيو",
        Jul: "يوليو", Aug: "أغسطس", Sep: "سبتمبر", Oct: "أكتوبر", Nov: "نوفمبر", Dec: "ديسمبر"
    };
    const localDate = value => value.replace(/[A-Za-z]+/g, word => dateNames[word] || word).replace(",", "،");

    function dynamicText(key) {
        if (/^\d+ days?$/.test(key)) return duration(key);
        const cooldown = key.match(/^You can request another link in (\d+)s\.$/);
        if (cooldown) return "يمكنك طلب رابط جديد بعد " + cooldown[1] + " ثانية.";
        let match = key.match(/^(Estimated delivery · within|Delivery window ·|Delivery within) (\d+ days?|1 minute \(test\))$/i);
        if (match) return (match[1] === "Delivery window ·" ? "مدة التوصيل · " : "التوصيل المتوقع خلال ") + duration(match[2]);
        match = key.match(/^(By|Delivery is expected by) (.+\d)\.?$/);
        if (match) return (match[1] === "By" ? "بحلول " : "من المتوقع وصول طلبك بحلول ") + localDate(match[2]);
        match = key.match(/^Estimated delivery (scheduled|updated) for (.+) \(within (\d+ days?)\)\.$/);
        if (match) return (match[1] === "updated" ? "تم تحديث موعد التوصيل إلى " : "تم تحديد موعد التوصيل في ") +
            localDate(match[2]) + " (خلال " + duration(match[3]) + ").";
        if (/^\d{2} [A-Z][a-z]{2} \d{4} · \d\d:\d\d UTC$/.test(key)) return localDate(key);
        match = key.match(/^Rate (\d) out of 5$/);
        if (match) return "تقييم " + match[1] + " من 5";
        match = key.match(/^(\d+) units?$/i);
        if (match) return match[1] + " وحدة";
        match = key.match(/^(\d+) orders awaiting a delivery estimate$/);
        if (match) return match[1] + " طلب بانتظار تحديد موعد التوصيل";
        match = key.match(/^Pay securely in PayPal\. The JOD total is converted to ([A-Z]{3}) for the payment\.$/);
        if (match) return "ادفع بأمان عبر PayPal. يُحوّل المبلغ من الدينار الأردني إلى " + match[1] + " عند الدفع.";
        return null;
    }

    function translated(source) {
        const key = source.trim().replace(/\s+/g, " ");
        const label = key.replace(/^←\s*/, "").replace(/\s*[→↗]$/, "");
        const value = translations.get(normalize(label)) || dynamicText(label);
        if (!value) return source;
        const arrow = key.endsWith("→") ? " ←" : key.endsWith("↗") ? " ↖" : "";
        return source.match(/^\s*/)[0] + (key.startsWith("←") ? "→ " : "") + value + arrow + source.match(/\s*$/)[0];
    }

    function localize(node, name, language) {
        const current = name ? node.getAttribute(name) : node.nodeValue;
        if (!current?.trim()) return;
        const saved = originals.get(node);
        const previous = saved?.get(name);
        const source = previous?.result === current ? previous.source : current;
        let result = source;
        if (language === "ar") {
            if (node.parentElement?.matches("title"))
                result = source.split(/( \| | · )/).map(translated).join("");
            else if (!name && node.parentElement?.matches(".steps-header h2 span"))
                result = source === "How" ? "كيف يعمل" : source === "Works" ? "؟" : translated(source);
            else result = translated(source);
        }
        if (result === current) return;
        // Avoid changing submitted values when a translated option has no explicit value.
        if (!name && node.parentElement?.matches("option:not([value])")) {
            const option = node.parentElement;
            option.value = option.value;
        }
        const fields = saved || new Map();
        fields.set(name, { source, result });
        originals.set(node, fields);
        if (name) node.setAttribute(name, result);
        else node.nodeValue = result;
    }

    function translateNode(node, language) {
        if (node.nodeType === Node.TEXT_NODE) {
            const parent = node.parentElement;
            if (!parent || !node.nodeValue.trim() || parent.matches("textarea,input") || parent.closest(excluded)) return;
            localize(node, "", language);
        } else if (node.nodeType === Node.ELEMENT_NODE && !node.closest(excluded)) {
            for (const name of attributes) {
                if (node.hasAttribute(name)) localize(node, name, language);
            }
        }
    }

    function translateTree(root, language) {
        translateNode(root, language);
        if (root.nodeType !== Node.ELEMENT_NODE) return;
        const walker = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
            acceptNode: node => node.nodeType === Node.ELEMENT_NODE && node.matches(excluded)
                ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT
        });
        while (walker.nextNode()) translateNode(walker.currentNode, language);
    }

    let languageMenuId = 0;

    function closeLanguageMenu(control, returnFocus) {
        const toggle = control?.querySelector("[data-language-toggle]");
        const menu = control?.querySelector("[data-language-menu]");
        if (!toggle || !menu || menu.hidden) return;
        menu.hidden = true;
        toggle.setAttribute("aria-expanded", "false");
        if (returnFocus) toggle.focus();
    }

    function closeOtherLanguageMenus(except) {
        document.querySelectorAll("[data-language-control]").forEach(control => {
            if (control !== except) closeLanguageMenu(control, false);
        });
    }

    function openLanguageMenu(control, focusChoice) {
        closeOtherLanguageMenus(control);
        const toggle = control.querySelector("[data-language-toggle]");
        const menu = control.querySelector("[data-language-menu]");
        menu.hidden = false;
        toggle.setAttribute("aria-expanded", "true");
        if (control.classList.contains("stockmind-language-control--admin") && window.matchMedia("(max-width: 800px)").matches) {
            const rect = toggle.getBoundingClientRect();
            const width = menu.offsetWidth;
            const height = menu.offsetHeight;
            const left = Math.max(8, Math.min(rect.left, window.innerWidth - width - 8));
            let top = rect.top - height - 8;
            if (top < 8) top = Math.min(window.innerHeight - height - 8, rect.bottom + 8);
            menu.style.left = left + "px";
            menu.style.top = Math.max(8, top) + "px";
        } else {
            menu.style.left = "";
            menu.style.top = "";
        }
        if (focusChoice) (menu.querySelector('[aria-checked="true"]') || menu.querySelector("[data-language-option]"))?.focus();
    }

    function makeLanguageOption(language, code, label) {
        const option = document.createElement("button");
        option.type = "button";
        option.className = "language-menu__option";
        option.dataset.languageOption = language;
        option.setAttribute("role", "menuitemradio");
        option.setAttribute("aria-checked", "false");
        const badge = document.createElement("span");
        badge.className = "language-menu__code";
        badge.setAttribute("aria-hidden", "true");
        badge.textContent = code;
        const text = document.createElement("span");
        text.className = "language-menu__name";
        text.textContent = label;
        const check = document.createElement("span");
        check.className = "language-menu__check";
        check.setAttribute("aria-hidden", "true");
        check.textContent = "✓";
        option.append(badge, text, check);
        option.addEventListener("click", () => {
            setLanguage(language);
            closeLanguageMenu(option.closest("[data-language-control]"), true);
        });
        return option;
    }

    function enhanceToggle(toggle, admin) {
        let control = toggle.closest("[data-language-control]");
        if (control) {
            control.classList.toggle("stockmind-language-control--admin", admin);
            return control;
        }
        control = document.createElement("div");
        control.className = "stockmind-language-control" + (admin ? " stockmind-language-control--admin" : "");
        control.dataset.languageControl = "true";
        // Standalone pages create the fallback button before mounting it.
        toggle.parentNode?.insertBefore(control, toggle);
        control.appendChild(toggle);

        toggle.className = "language-toggle";
        toggle.innerHTML = '<i class="bi bi-translate" aria-hidden="true"></i><span class="language-visible-label" data-language-visible-label>Language</span><span class="language-caret" aria-hidden="true"></span>';
        toggle.setAttribute("aria-haspopup", "menu");
        toggle.setAttribute("aria-expanded", "false");
        toggle.setAttribute("aria-controls", "stockmind-language-menu-" + (++languageMenuId));
        const menu = document.createElement("div");
        menu.className = "language-menu";
        menu.id = toggle.getAttribute("aria-controls");
        menu.dataset.languageMenu = "true";
        menu.setAttribute("role", "menu");
        menu.hidden = true;
        menu.append(makeLanguageOption("ar", "AR", "العربية"), makeLanguageOption("en", "EN", "English"));
        control.appendChild(menu);

        toggle.addEventListener("click", () => {
            if (menu.hidden) openLanguageMenu(control, false);
            else closeLanguageMenu(control, false);
        });
        toggle.addEventListener("keydown", event => {
            if (event.key === "ArrowDown" || event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                openLanguageMenu(control, true);
            }
        });
        menu.addEventListener("keydown", event => {
            const options = [...menu.querySelectorAll("[data-language-option]")];
            const index = options.indexOf(document.activeElement);
            let target = null;
            if (event.key === "Escape") {
                event.preventDefault();
                closeLanguageMenu(control, true);
            } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                const delta = event.key === "ArrowDown" ? 1 : -1;
                target = options[(index + delta + options.length) % options.length];
            } else if (event.key === "Home") target = options[0];
            else if (event.key === "End") target = options.at(-1);
            if (target) {
                event.preventDefault();
                target.focus();
            }
        });
        return control;
    }

    function updateToggle(toggle, language) {
        const isArabic = language === "ar";
        const control = toggle.closest("[data-language-control]");
        const label = toggle.querySelector("[data-language-visible-label]");
        if (label) label.textContent = isArabic ? "اللغة" : "Language";
        toggle.classList.toggle("is-arabic", isArabic);
        toggle.setAttribute("aria-label", isArabic ? "اختيار اللغة، الحالية العربية" : "Choose language, current language English");
        toggle.title = isArabic ? "اختيار اللغة" : "Choose language";
        control?.querySelectorAll("[data-language-option]").forEach(option => {
            const selected = option.dataset.languageOption === language;
            option.setAttribute("aria-checked", String(selected));
            option.classList.toggle("is-selected", selected);
        });
    }

    function ensureLanguageStyles() {
        if (document.querySelector('link[data-stockmind-language-style]')) return;
        const style = document.createElement("link");
        style.rel = "stylesheet";
        style.href = "/github-assets/components/language-picker.css?v=language-6";
        style.dataset.stockmindLanguageStyle = "true";
        document.head?.appendChild(style);
    }

    function ensureNavIconGroup(navActions) {
        let group = navActions.querySelector(".nav-icon-group");
        if (group) return group;
        group = document.createElement("div");
        group.className = "nav-icon-group";
        group.dataset.navIconGroup = "true";
        group.setAttribute("role", "group");
        const controls = [...navActions.children].filter(item => item.matches(
            ".navbar-notifications,.navbar-cart-link,.favorite-icon,.stockmind-theme-control,.stockmind-language-control,[data-language-toggle]"));
        navActions.insertBefore(group, controls[0] || null);
        controls.forEach(item => group.appendChild(item));
        return group;
    }

    function ensureToggle() {
        let toggles = [...document.querySelectorAll("[data-language-toggle]")];
        const navActions = document.getElementById("navActions");
        const adminSidebar = document.querySelector(".admin-sidebar");

        // A few preview pages load navbar.html asynchronously. If the language
        // script runs first, it may create a floating fallback; move the control
        // into the real navbar as soon as that navbar becomes available.
        if (navActions) {
            const group = ensureNavIconGroup(navActions);
            let navToggle = group.querySelector("[data-language-toggle]");
            if (!navToggle) {
                navToggle = document.createElement("button");
                navToggle.type = "button";
                navToggle.className = "language-toggle";
                navToggle.dataset.languageToggle = "true";
                navToggle.innerHTML = '<i class="bi bi-translate" aria-hidden="true"></i>';
                group.appendChild(navToggle);
            }
            const control = enhanceToggle(navToggle, false);
            if (control.parentNode !== group) group.insertBefore(control, group.firstElementChild);
            document.querySelectorAll(".stockmind-language-control--floating").forEach(item => item.remove());
            toggles = [navToggle];
        } else if (adminSidebar) {
            let adminToggle = adminSidebar.querySelector("[data-language-toggle]") || toggles[0];
            const bottom = adminSidebar.querySelector(".sidebar-bottom");
            if (!adminToggle) {
                adminToggle = document.createElement("button");
                adminToggle.type = "button";
                adminToggle.dataset.languageToggle = "true";
                (bottom || adminSidebar).appendChild(adminToggle);
            }
            const control = enhanceToggle(adminToggle, true);
            if (bottom && control.parentNode !== bottom) bottom.insertBefore(control, bottom.firstElementChild);
            document.querySelectorAll(".stockmind-language-control--floating").forEach(item => item.remove());
            toggles = [adminToggle];
        } else if (!toggles.length && document.body) {
            const toggle = document.createElement("button");
            toggle.type = "button";
            toggle.dataset.languageToggle = "true";
            const control = enhanceToggle(toggle, false);
            control.classList.add("stockmind-language-control--floating");
            document.body.appendChild(control);
            toggles = [toggle];
        }

        toggles.forEach(toggle => {
            const control = enhanceToggle(toggle, Boolean(toggle.closest(".admin-sidebar")));
            if (control.parentNode === document.body) control.classList.add("stockmind-language-control--floating");
            updateToggle(toggle, getLanguage());
        });
    }

    function applyLanguage(language) {
        const normalized = supported.has(language) ? language : "en";
        document.documentElement.lang = normalized;
        document.documentElement.dir = normalized === "ar" ? "rtl" : "ltr";
        document.body?.classList.toggle("is-rtl", normalized === "ar");
        if (document.body) document.body.dataset.language = normalized;
        translateTree(document.body, normalized);
        const title = document.querySelector("title");
        if (title) translateTree(title, normalized);
        document.querySelectorAll("[data-language-toggle]").forEach(toggle => updateToggle(toggle, normalized));
        window.dispatchEvent(new CustomEvent("stockMindLanguageChanged", { detail: { language: normalized } }));
    }

    function setLanguage(language) {
        const normalized = supported.has(language) ? language : "en";
        try { localStorage.setItem(STORAGE_KEY, normalized); } catch { /* private browsing */ }
        applyLanguage(normalized);
    }

    window.stockMindLanguage = { get: getLanguage, set: setLanguage, apply: applyLanguage };

    function initialize() {
        ensureLanguageStyles();
        ensureToggle();
        applyLanguage(getLanguage());
        document.addEventListener("click", event => {
            if (!event.target.closest?.("[data-language-control]")) closeOtherLanguageMenus(null);
        });
        document.addEventListener("keydown", event => {
            if (event.key === "Escape") document.querySelectorAll("[data-language-control]").forEach(control => closeLanguageMenu(control, false));
        });
        window.addEventListener("storage", event => {
            if (event.key === STORAGE_KEY) applyLanguage(supported.has(event.newValue) ? event.newValue : "en");
        });

        // Translate only changed content. In particular, never rescan the
        // entire document for an animation frame or a shipment refresh.
        const observer = new MutationObserver(records => {
            const language = document.documentElement.lang;
            const changed = new Set();
            let navigationChanged = false;
            for (const record of records) {
                if (record.type !== "childList") {
                    if (language === "ar") translateNode(record.target, language);
                    continue;
                }
                for (const node of record.addedNodes) {
                    if (node.nodeType === Node.ELEMENT_NODE &&
                        (node.matches("#navActions,.admin-sidebar,[data-language-toggle]") || node.querySelector("#navActions,.admin-sidebar,[data-language-toggle]"))) {
                        navigationChanged = true;
                    }
                    if (language === "ar") changed.add(node);
                }
            }
            if (navigationChanged) ensureToggle();
            for (const node of changed) {
                if (node.isConnected && !changed.has(node.parentNode)) translateTree(node, language);
            }
        });
        observer.observe(document.body, {
            childList: true, subtree: true, characterData: true, attributeFilter: attributes
        });
    }

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initialize, { once: true });
    else initialize();
})();
