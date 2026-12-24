(function (global) {
  const TRANSLATIONS = {
    en: {
      // Shared topbar & controls
      brand_name: 'Smart Advisor',
      brand_tag: 'Academic Registration',
      dark_mode: 'Dark Mode',
      light_mode: 'Light Mode',
      lang_switch_label: 'العربية',
      lang_switch_aria: 'Switch language to Arabic',

      // Nav steps
      nav_verify: 'Verify Plan',
      nav_eligible: 'Eligible Courses',
      nav_schedule: 'Build Schedule',
      step_1_title: '1. Upload Plan',
      step_1_sub: 'Completed',
      step_2_title: '2. Confirm Courses',
      step_2_sub: 'Review & Verify',
      step_3_title: '3. Eligible Courses',
      step_3_sub: 'Rules Check',
      step_4_title: '4. Build Schedule',
      step_4_sub: 'Timetable Studio',
      step_completed: 'Completed',
      step_active: 'Current Step',
      step_upcoming: 'Upcoming',

      // Login screen
      login_title: 'Login Screen',
      login_id_label: 'User or Student ID',
      login_id_placeholder: 'Enter Student Email or ID',
      login_password_label: 'Password',
      login_btn: 'Log In',
      login_forgot: 'Forgot Password?',

      // Admin screen
      admin_title: 'Admin Dashboard',
      admin_subtitle: 'Schedule & CSV Import',
      admin_upload_title: 'Upload CSV File',
      admin_upload_sub: 'Upload catalog or timetable CSV file to import into schedule category',
      admin_no_file: 'No file uploaded',
      admin_upload_btn: 'Upload CSV',
      admin_drag_hint_prefix: 'Drag and drop another file or',
      admin_browse: 'browse',
      admin_drag_hint_suffix: 'to replace',
      admin_table_title: 'Category for Schedule',
      admin_filter_chip: 'Category: Schedule',
      admin_restore_filter: '+ Filter: Schedule',
      admin_table_sub: 'Manage and review imported schedule data',
      col_subject: 'Subject',
      col_day: 'Day',
      col_time: 'Time',
      col_room: 'Room',
      col_category: 'Category',

      // Advisor screen
      advisor_title: 'Academic Advisor Screen',
      advisor_subtitle: 'Advisor Review Dashboard — Student Union Schedule Review & Approvals',
      adv_pending: 'Pending Review',
      adv_high_credit: 'Requires Approval (>18 Credits)',
      adv_approved_today: 'Approved Today',
      adv_probation: 'On Probation (Max 12 Hrs)',
      adv_queue_title: 'Review Queue',
      adv_search_placeholder: 'Search student name or ID...',
      adv_review_title: 'Schedule Review',
      adv_student: 'Student',
      adv_id: 'ID',
      adv_gpa: 'GPA',
      adv_completed: 'Completed',
      adv_attached_plan: 'Attached Plan',
      adv_request_heading: "Student's Request & Preference Parse",
      adv_no_request: 'No student request selected yet.',
      adv_proposed_heading: 'Proposed Schedule',
      adv_col_course: 'Course',
      adv_col_section: 'Section',
      adv_col_days: 'Days',
      adv_col_time: 'Time',
      adv_col_room: 'Room',
      adv_col_credits: 'Credits',
      adv_col_rule: 'Rule Check',
      adv_action_heading: 'Advisor Action & Feedback',
      adv_notes_label: 'Advisor Review Notes (Optional)',
      adv_notes_placeholder: 'Write advisor review notes or feedback for the student...',
      adv_return_btn: 'Return to Student with Feedback',
      adv_approve_btn: 'Approve & Sign Off Schedule',

      // Student Verify screen
      sv_badge: 'Step 1–2 · Plan Verification',
      sv_title: 'Upload & Verify Study Plan',
      sv_subtitle: 'Review parsed courses, resolve ambiguities, and verify your GPA before generating schedules.',
      sv_uploaded: 'Uploaded',
      sv_privacy: 'Name & University ID stripped before AI processing',
      sv_replace_file: 'Upload / Replace File',
      sv_reupload: 'Re-upload',
      sv_no_file_status: 'Upload a PDF or image of your study plan',
      sv_courses_title: 'Parsed Courses & Grades',
      sv_courses_sub: 'Verify course codes, names, and grades extracted from your study plan',
      sv_col_code: 'Code',
      sv_col_name: 'Course Name',
      sv_col_grade: 'Grade',
      sv_col_credits: 'Credits',
      sv_col_status: 'Status',
      sv_gpa_title: 'Calculated vs Printed Check',
      sv_calc_gpa: 'Calculated GPA',
      sv_print_gpa: 'Printed GPA',
      sv_gpa_match: 'GPA Match',
      sv_gpa_perfect: 'Perfect match detected',
      sv_hours_label: 'Completed Hours',
      sv_hours_caption: '0% completed toward degree requirements',
      sv_core: 'Core Curriculum',
      sv_major: 'Major Requirements',
      sv_electives: 'Electives',
      sv_transfer: 'Transfer Credits',
      sv_confirm_btn: 'Confirm Plan & Continue',
      sv_empty_courses: 'No parsed courses yet. Upload your study plan to extract and verify courses.',
      sv_hu_sync_title: 'Sync Online from HU Academic Progress API',
      sv_hu_sync_sub: 'Fetch and parse your live study plan PDF directly using your Student Number and Footer key (before encryption).',
      sv_hu_refresh: 'Refresh Linked HU Plan',
      sv_hu_std_no: 'Student Number',
      sv_hu_footer_key: 'Footer Key (Before Encryption)',
      sv_hu_sync_btn: 'Fetch & Parse Online',
      sv_fallback_title: 'Online study plan did not appear',
      sv_fallback_msg: 'We could not load your academic progress report online. You can upload your study plan PDF or image (PNG / JPG) below instead.',
      sv_fallback_btn: 'Upload Study Plan (PDF / PNG)',

      // Student Eligible screen
      se_badge: 'Step 3 · Eligibility Engine (R1–R9)',
      se_title: 'What Can I Take This Term?',
      se_subtitle: 'Deterministic eligibility check based on your confirmed plan, prerequisites, and registration guide.',
      se_kpi_allowed: 'Allowed Courses',
      se_kpi_blocked: 'Restricted Courses',
      se_kpi_credits: 'Available Credits',
      se_tab_all: 'All',
      se_tab_allowed: 'Allowed This Term',
      se_tab_blocked: 'Not Allowed',
      se_allowed_title: 'Allowed This Term',
      se_allowed_sub: 'Courses you are eligible to take this semester based on prerequisites and degree plan',
      se_blocked_title: 'Not Allowed This Term',
      se_blocked_sub: 'Courses currently unavailable with explicit rule codes and Registration Guide citations',
      se_col_code: 'Course Code',
      se_col_name: 'Course Name',
      se_col_credits: 'Credits',
      se_col_difficulty: 'Difficulty',
      se_col_reason: 'Reason',
      se_col_source: 'Source',
      se_col_restriction: 'Status / Restriction',
      se_proceed_btn: 'Proceed to Build Schedule',
      se_empty_allowed: 'No eligible courses loaded yet. Confirm your study plan to run eligibility checks.',
      se_empty_blocked: 'No restricted courses loaded yet.',

      // Student Schedule screen
      st_badge: 'Step 4 · Timetable Studio',
      st_title: 'Build Your Weekly Schedule',
      st_subtitle: 'Describe your ideal semester in Arabic or English and get up to 3 rule-verified schedules.',
      st_upload_title: 'Student Study Plan',
      st_upload_sub: 'PDF, PNG, or JPG — Personal info is stripped server-side before AI processing',
      st_uploaded_ok: 'Uploaded successfully',
      st_change_file: 'Change File',
      st_or: 'or',
      st_browse_file: 'Browse File',
      st_drop_hint: 'Drag & drop or click to upload study plan',
      st_verify_link: 'Go to Plan Verification →',
      st_prompt_title: 'Schedule Preferences & Conditions',
      st_prompt_sub: 'Write naturally in Arabic or English — hard rules (R1–R9) are always enforced.',
      st_prompt_label: 'Your Request',
      st_prompt_placeholder: 'e.g. بدي أسجل 15 ساعة، بدون محاضرات الساعة 8، والخميس فاضي إذا بتقدر...',
      st_presets_label: 'Quick presets:',
      st_preset_1: "Sara's Arabic Example (15 cr)",
      st_preset_2: '15 cr · No 8 AM · Thu free',
      st_preset_3: 'Test S5 Refusal (24 hrs)',
      st_generate_btn: 'Generate Schedule',
      st_suggested_title: 'Suggested Schedule',
      st_recommended_badge: 'Rules Verified (R1–R9)',
      st_accept_btn: 'Accept Schedule',
      st_accepted_btn: 'Schedule Accepted',
      st_cycle_btn: 'Next Option',
      st_col_course: 'Course & Subject',
      st_col_day: 'Day',
      st_col_time: 'Time Slot',
      st_col_location: 'Location',
      st_col_type: 'Type',
      st_col_status: 'Status',
      st_export_btn: 'Export to Calendar',
      st_save_btn: 'Save to Profile',
      st_guide_title: 'Ask the Registration Guide',
      st_guide_badge: 'Verbatim Quotes Only',
      st_guide_sub: 'Answers strictly with exact quotes & article citations from the Registration Guide, or refuses out-of-scope queries.',
      st_guide_placeholder: 'e.g. When can I repeat a course? / وين موقف الباصات؟',
      st_guide_btn: 'Ask Guide',
      st_empty_schedule: 'No schedule generated yet. Confirm your study plan and submit your preferences above.',
    },
    ar: {
      // Shared topbar & controls
      brand_name: 'المرشد الذكي',
      brand_tag: 'التسجيل الأكاديمي',
      dark_mode: 'الوضع الداكن',
      light_mode: 'الوضع الفاتح',
      lang_switch_label: 'English',
      lang_switch_aria: 'التبديل إلى اللغة الإنجليزية',

      // Nav steps
      nav_verify: 'التحقق من الخطة',
      nav_eligible: 'المواد المتاحة',
      nav_schedule: 'بناء الجدول',
      step_1_title: '١. رفع الخطة',
      step_1_sub: 'مكتمل',
      step_2_title: '٢. تأكيد المواد',
      step_2_sub: 'مراجعة وتدقيق',
      step_3_title: '٣. المواد المتاحة',
      step_3_sub: 'فحص القواعد',
      step_4_title: '٤. بناء الجدول',
      step_4_sub: 'استوديو الجدول',
      step_completed: 'مكتمل',
      step_active: 'الخطوة الحالية',
      step_upcoming: 'قادم',

      // Login screen
      login_title: 'تسجيل الدخول',
      login_id_label: 'البريد الإلكتروني أو الرقم الجامعي',
      login_id_placeholder: 'أدخل البريد الإلكتروني أو الرقم الجامعي',
      login_password_label: 'كلمة المرور',
      login_btn: 'دخول',
      login_forgot: 'نسيت كلمة المرور؟',

      // Admin screen
      admin_title: 'لوحة تحكم المسؤول',
      admin_subtitle: 'الجدول الدراسي واستيراد ملفات CSV',
      admin_upload_title: 'رفع ملف CSV',
      admin_upload_sub: 'ارفع ملف دليل المواد أو الجدول الدراسي لاستيراده مباشرة',
      admin_no_file: 'لم يتم رفع ملف',
      admin_upload_btn: 'رفع CSV',
      admin_drag_hint_prefix: 'اسحب وأفلت ملفاً آخر أو',
      admin_browse: 'تصفح',
      admin_drag_hint_suffix: 'للاستبدال',
      admin_table_title: 'فئة الجدول الدراسي',
      admin_filter_chip: 'الفئة: الجدول',
      admin_restore_filter: '+ تصفية: الجدول',
      admin_table_sub: 'إدارة ومراجعة بيانات الجدول المستوردة',
      col_subject: 'المادة',
      col_day: 'اليوم',
      col_time: 'الوقت',
      col_room: 'القاعة',
      col_category: 'الفئة',

      // Advisor screen
      advisor_title: 'شاشة المرشد الأكاديمي',
      advisor_subtitle: 'لوحة المراجعة — اعتماد ومراجعة جداول الطلبة',
      adv_pending: 'بانتظار المراجعة',
      adv_high_credit: 'يتطلب موافقة (>18 ساعة)',
      adv_approved_today: 'تم اعتماده اليوم',
      adv_probation: 'إنذار أكاديمي (حد 12 ساعة)',
      adv_queue_title: 'قائمة المراجعة',
      adv_search_placeholder: 'ابحث باسم الطالب أو الرقم الجامعي...',
      adv_review_title: 'مراجعة الجدول',
      adv_student: 'الطالب',
      adv_id: 'الرقم',
      adv_gpa: 'المعدل',
      adv_completed: 'المنجز',
      adv_attached_plan: 'الخطة المرفقة',
      adv_request_heading: 'طلب الطالب وتحليل التفضيلات',
      adv_no_request: 'لم يتم اختيار طلب طالب بعد.',
      adv_proposed_heading: 'الجدول المقترح',
      adv_col_course: 'المادة',
      adv_col_section: 'الشعبة',
      adv_col_days: 'الأيام',
      adv_col_time: 'الوقت',
      adv_col_room: 'القاعة',
      adv_col_credits: 'الساعات',
      adv_col_rule: 'فحص القواعد',
      adv_action_heading: 'قرار وملاحظات المرشد',
      adv_notes_label: 'ملاحظات المراجعة (اختياري)',
      adv_notes_placeholder: 'اكتب ملاحظاتك أو توصياتك للطالب...',
      adv_return_btn: 'إرجاع للطالب مع ملاحظات',
      adv_approve_btn: 'اعتماد وتوقيع الجدول',

      // Student Verify screen
      sv_badge: 'الخطوة ١–٢ · تدقيق الخطة',
      sv_title: 'رفع وتدقيق الخطة الدراسية',
      sv_subtitle: 'راجع المواد المستخرجة وحل أي التباس وتأكد من المعدل قبل إنشاء جدولك.',
      sv_uploaded: 'تم الرفع',
      sv_privacy: 'يتم حذف الاسم والرقم الجامعي تلقائياً قبل أي معالجة بالذكاء الاصطناعي',
      sv_replace_file: 'رفع / استبدال ملف',
      sv_reupload: 'إعادة الرفع',
      sv_no_file_status: 'ارفع ملف PDF أو صورة لخطتك الدراسية',
      sv_courses_title: 'المواد والعلامات المستخرجة',
      sv_courses_sub: 'تحقق من رموز المواد وأسمائها والعلامات المستخرجة من خطتك',
      sv_col_code: 'الرمز',
      sv_col_name: 'اسم المادة',
      sv_col_grade: 'العلامة',
      sv_col_credits: 'الساعات',
      sv_col_status: 'الحالة',
      sv_gpa_title: 'مقارنة المعدل المحسوب والمطبوع',
      sv_calc_gpa: 'المعدل المحسوب',
      sv_print_gpa: 'المعدل المطبوع',
      sv_gpa_match: 'المعدل متطابق',
      sv_gpa_perfect: 'تم التحقق من التطابق التام',
      sv_hours_label: 'الساعات المنجزة',
      sv_hours_caption: '0% مكتمل من متطلبات التخرج',
      sv_core: 'متطلبات الجامعة',
      sv_major: 'متطلبات التخصص',
      sv_electives: 'المواد الاختيارية',
      sv_transfer: 'الساعات المعادلة',
      sv_confirm_btn: 'تأكيد الخطة والمتابعة',
      sv_empty_courses: 'لا توجد مواد مستخرجة بعد. ارفع خطتك الدراسية لاستخراج المواد والتحقق منها.',
      sv_hu_sync_title: 'مزامنة الخطة إلكترونياً من بوابة الجامعة الهاشمية',
      sv_hu_sync_sub: 'اجلب وحلّل ملف خطتك الدراسية مباشرة باستخدام الرقم الجامعي ومفتاح Footer (قبل التشفير).',
      sv_hu_refresh: 'تحديث الخطة من البوابة',
      sv_hu_std_no: 'الرقم الجامعي',
      sv_hu_footer_key: 'مفتاح Footer (قبل التشفير)',
      sv_hu_sync_btn: 'جلب وتحليل إلكترونياً',
      sv_fallback_title: 'لم تظهر الخطة الدراسية إلكترونياً',
      sv_fallback_msg: 'تعذر تحميل تقرير التقدم الأكاديمي إلكترونياً. يمكنك رفع ملف خطتك الدراسية (PDF أو صورة PNG/JPG) يدوياً أدناه.',
      sv_fallback_btn: 'رفع الخطة الدراسية (PDF / PNG)',

      // Student Eligible screen
      se_badge: 'الخطوة ٣ · محرك الأهلية (R1–R9)',
      se_title: 'ما المواد التي يمكنني تسجيلها؟',
      se_subtitle: 'فحص دقيق للأهلية بناءً على خطتك المؤكدة والمتطلبات السابقة ودليل التسجيل.',
      se_kpi_allowed: 'المواد المتاحة',
      se_kpi_blocked: 'المواد الممنوعة',
      se_kpi_credits: 'الساعات المتاحة',
      se_tab_all: 'الكل',
      se_tab_allowed: 'المتاحة هذا الفصل',
      se_tab_blocked: 'غير المتاحة',
      se_allowed_title: 'المواد المتاحة هذا الفصل',
      se_allowed_sub: 'المواد التي يحق لك تسجيلها بناءً على المتطلبات السابقة والجدول المطروح',
      se_blocked_title: 'المواد غير المتاحة هذا الفصل',
      se_blocked_sub: 'المواد الممنوعة مع رمز القاعدة والمرجع الحرفي من دليل التسجيل',
      se_col_code: 'رمز المادة',
      se_col_name: 'اسم المادة',
      se_col_credits: 'الساعات',
      se_col_difficulty: 'الصعوبة',
      se_col_reason: 'السبب',
      se_col_source: 'المرجع',
      se_col_restriction: 'الحالة / القيد',
      se_proceed_btn: 'المتابعة لبناء الجدول',
      se_empty_allowed: 'لم يتم تحميل المواد المتاحة بعد. أكّد خطتك الدراسية أولاً.',
      se_empty_blocked: 'لا توجد مواد ممنوعة محمّلة بعد.',

      // Student Schedule screen
      st_badge: 'الخطوة ٤ · استوديو الجدول',
      st_title: 'ابنِ جدولك الأسبوعي المثالي',
      st_subtitle: 'اكتب طلبك بالعربية أو الإنجليزية لتحصل على حتى 3 جداول مطابقة تماماً لقواعد التسجيل.',
      st_upload_title: 'الخطة الدراسية للطالب',
      st_upload_sub: 'PDF أو PNG أو JPG — يتم حذف البيانات الشخصية على الخادم قبل الذكاء الاصطناعي',
      st_uploaded_ok: 'تم الرفع بنجاح',
      st_change_file: 'تغيير الملف',
      st_or: 'أو',
      st_browse_file: 'تصفح ملف',
      st_drop_hint: 'اسحب وأفلت أو انقر لرفع الخطة الدراسية',
      st_verify_link: 'الذهاب لتدقيق الخطة ←',
      st_prompt_title: 'شروط وتفضيلات الجدول',
      st_prompt_sub: 'اكتب بطبيعتك بالعربية أو الإنجليزية — قواعد التسجيل (R1–R9) مطبّقة دائماً.',
      st_prompt_label: 'طلبك الدراسي',
      st_prompt_placeholder: 'مثال: بدي أسجل 15 ساعة، بدون محاضرات الساعة 8، والخميس فاضي إذا بتقدر...',
      st_presets_label: 'أمثلة سريعة:',
      st_preset_1: 'مثال سارة بالعربية (15 ساعة)',
      st_preset_2: '15 ساعة · بدون 8 صباحاً · الخميس فاضي',
      st_preset_3: 'اختبار رفض S5 (24 ساعة)',
      st_generate_btn: 'إنشاء الجدول',
      st_suggested_title: 'الجدول المقترح',
      st_recommended_badge: 'مطابق للقواعد (R1–R9)',
      st_accept_btn: 'اعتماد الجدول',
      st_accepted_btn: 'تم اعتماد الجدول',
      st_cycle_btn: 'الخيار التالي',
      st_col_course: 'المادة والرمز',
      st_col_day: 'الأيام',
      st_col_time: 'الوقت',
      st_col_location: 'القاعة',
      st_col_type: 'النوع',
      st_col_status: 'الحالة',
      st_export_btn: 'تصدير للتقويم',
      st_save_btn: 'حفظ في الملف',
      st_guide_title: 'اسأل دليل التسجيل',
      st_guide_badge: 'اقتباسات حرفية فقط',
      st_guide_sub: 'يجيب حصرياً باقتباسات حرفية وأرقام المواد من دليل التسجيل، ويرفض الأسئلة خارج النطاق.',
      st_guide_placeholder: 'مثال: متى يمكنني إعادة مادة؟ / وين موقف الباصات؟',
      st_guide_btn: 'اسأل الدليل',
      st_empty_schedule: 'لم يتم إنشاء جدول بعد. أكّد خطتك الدراسية وأرسل طلبك بالأعلى.',
    },
  };

  function getLang() {
    return localStorage.getItem('lang') === 'ar' ? 'ar' : 'en';
  }

  function t(key) {
    const lang = getLang();
    return (TRANSLATIONS[lang] && TRANSLATIONS[lang][key]) || TRANSLATIONS.en[key] || key;
  }

  function updateThemeLabel() {
    const isDark = document.documentElement.classList.contains('dark');
    document.querySelectorAll('.theme-toggle-label').forEach((el) => {
      el.textContent = isDark ? t('light_mode') : t('dark_mode');
    });
  }

  function applyLanguage(lang) {
    const safeLang = lang === 'ar' ? 'ar' : 'en';
    localStorage.setItem('lang', safeLang);
    document.documentElement.lang = safeLang;
    document.documentElement.dir = safeLang === 'ar' ? 'rtl' : 'ltr';

    document.querySelectorAll('[data-i18n]').forEach((el) => {
      const key = el.getAttribute('data-i18n');
      if (key) el.textContent = t(key);
    });

    document.querySelectorAll('[data-i18n-placeholder]').forEach((el) => {
      const key = el.getAttribute('data-i18n-placeholder');
      if (key) el.setAttribute('placeholder', t(key));
    });

    document.querySelectorAll('#langToggle').forEach((btn) => {
      btn.setAttribute('aria-label', t('lang_switch_aria'));
      const label = btn.querySelector('.lang-toggle-label');
      if (label) label.textContent = t('lang_switch_label');
    });

    updateThemeLabel();
    document.dispatchEvent(new CustomEvent('app:languageChanged', { detail: { lang: safeLang } }));
  }

  function init() {
    applyLanguage(getLang());

    document.querySelectorAll('#langToggle').forEach((btn) => {
      btn.addEventListener('click', () => {
        applyLanguage(getLang() === 'ar' ? 'en' : 'ar');
      });
    });

    const themeBtn = document.getElementById('darkModeToggle');
    if (themeBtn) {
      const observer = new MutationObserver(() => updateThemeLabel());
      observer.observe(document.documentElement, { attributes: true, attributeFilter: ['class'] });
    }
  }

  global.I18n = { getLang, t, applyLanguage, updateThemeLabel };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', init);
  } else {
    init();
  }
})(window);
