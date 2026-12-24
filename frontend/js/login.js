const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const langToggle = document.getElementById('langToggle');
const loginForm = document.getElementById('loginForm');
const studentIdInput = document.getElementById('studentId');
const passwordInput = document.getElementById('password');
const togglePasswordBtn = document.getElementById('togglePassword');
const eyeOpenIcon = document.getElementById('eyeOpenIcon');
const eyeClosedIcon = document.getElementById('eyeClosedIcon');
const loginBtn = document.getElementById('loginBtn');
const loginBtnLabel = document.getElementById('loginBtnLabel');
const loginSpinner = document.getElementById('loginSpinner');
const forgotPasswordBtn = document.getElementById('forgotPasswordBtn');
const formMessage = document.getElementById('formMessage');
const toastContainer = document.getElementById('toastContainer');

const I18N = {
  en: {
    brandName: 'Smart Registration Advisor',
    brandSub: 'Academic Schedule & Guide Assistant',
    darkMode: 'Dark Mode',
    welcomeBack: 'Welcome Back',
    loginSubtitle: 'Sign in to manage your study plan and build conflict-free schedules',
    idOrEmailLabel: 'Student ID or Email',
    passwordLabel: 'Password',
    rememberMe: 'Remember me',
    forgotPassword: 'Forgot Password?',
    logIn: 'Log In',
    loggingIn: 'Signing in...',
    passwordOnlyHint: 'Already verified your HU OTP once? Sign in with your password only — no SMS needed.',
    newStudent: 'New student?',
    createAccountLink: 'Create an account →',
    privacyBadge: 'Zero PII sent to AI · Student plans are private and hidden from admins',
    missingFields: 'Please enter both your Student ID / Email and Password.',
    forgotInfo: 'Password reset instructions will be sent to your registered student email.',
  },
  ar: {
    brandName: 'المرشد الذكي للتسجيل',
    brandSub: 'مساعد الجدول الدراسي ودليل التسجيل',
    darkMode: 'الوضع الداكن',
    welcomeBack: 'أهلاً بعودتك',
    loginSubtitle: 'سجّل الدخول لإدارة خطتك الدراسية وبناء جدول خالٍ من التعارضات',
    idOrEmailLabel: 'الرقم الجامعي أو البريد الإلكتروني',
    passwordLabel: 'كلمة المرور',
    rememberMe: 'تذكرني',
    forgotPassword: 'نسيت كلمة المرور؟',
    logIn: 'تسجيل الدخول',
    loggingIn: 'جارٍ تسجيل الدخول...',
    passwordOnlyHint: 'هل فعّلت رمز التحقق مرة واحدة سابقاً؟ سجّل الدخول بكلمة المرور فقط دون رسالة SMS.',
    newStudent: 'طالب جديد؟',
    createAccountLink: 'إنشاء حساب طالب ←',
    privacyBadge: 'لا تُرسل بياناتك الشخصية للذكاء الاصطناعي · خطتك الدراسية مخفية عن المشرفين',
    missingFields: 'يرجى إدخال الرقم الجامعي أو البريد الإلكتروني وكلمة المرور.',
    forgotInfo: 'سيتم إرسال تعليمات استعادة كلمة المرور إلى بريدك الجامعي المسجل.',
  },
};

let currentLang = localStorage.getItem('lang') === 'ar' ? 'ar' : 'en';

function applyLanguage(lang) {
  currentLang = lang;
  localStorage.setItem('lang', lang);
  htmlEl.lang = lang;
  htmlEl.dir = lang === 'ar' ? 'rtl' : 'ltr';

  const dict = I18N[lang];
  document.querySelectorAll('[data-i18n]').forEach((el) => {
    const key = el.getAttribute('data-i18n');
    if (dict[key]) el.textContent = dict[key];
  });
}

applyLanguage(currentLang);
langToggle.addEventListener('click', () => applyLanguage(currentLang === 'en' ? 'ar' : 'en'));

// ---- Dark Mode ----
function applyTheme(isDark) {
  htmlEl.classList.toggle('dark', isDark);
  darkModeToggle.setAttribute('aria-checked', String(isDark));
  localStorage.setItem('theme', isDark ? 'dark' : 'light');
}

if (localStorage.getItem('theme') === 'dark') {
  applyTheme(true);
}

darkModeToggle.addEventListener('click', () => {
  applyTheme(!htmlEl.classList.contains('dark'));
});

// ---- Password Visibility ----
togglePasswordBtn.addEventListener('click', () => {
  const isPassword = passwordInput.type === 'password';
  passwordInput.type = isPassword ? 'text' : 'password';
  togglePasswordBtn.setAttribute('aria-label', isPassword ? 'Hide password' : 'Show password');
  eyeOpenIcon.classList.toggle('hidden', isPassword);
  eyeClosedIcon.classList.toggle('hidden', !isPassword);
});

// ---- Helpers ----
function showMessage(text, type) {
  formMessage.textContent = text;
  formMessage.className = `form-message ${type}`;
}

function clearMessage() {
  formMessage.textContent = '';
  formMessage.className = 'form-message hidden';
}

function showToast(text) {
  const toast = document.createElement('div');
  toast.className = 'toast';
  toast.textContent = text;
  toastContainer.appendChild(toast);
  setTimeout(() => toast.remove(), 3000);
}

function setLoading(loading) {
  loginBtn.disabled = loading;
  loginSpinner.classList.toggle('hidden', !loading);
  loginBtnLabel.textContent = loading ? I18N[currentLang].loggingIn : I18N[currentLang].logIn;
}

// ---- Login Form Submit ----
// Supports both standard JWT login (/api/auth/login) and HU password-only student login (/api/hu/login)
loginForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  clearMessage();

  const identifier = studentIdInput.value.trim();
  const password = passwordInput.value;

  if (!identifier || !password) {
    showMessage(I18N[currentLang].missingFields, 'error');
    return;
  }

  setLoading(true);

  try {
    const looksLikeStudentNumber = /^\d{6,10}$/.test(identifier);

    if (looksLikeStudentNumber) {
      // Try HU password-only login first (0 OTP calls), fall back to /api/auth/login
      try {
        const huData = await ApiClient.request('/hu/login', {
          method: 'POST',
          body: JSON.stringify({ studentNumber: identifier, password }),
        });

        if (huData?.success && (huData?.sessionToken || huData?.authToken)) {
          if (huData.sessionToken) {
            localStorage.setItem('huSessionToken', huData.sessionToken);
          }
          ApiClient.setAuth(huData.authToken || huData.sessionToken, {
            id: huData.studentId,
            role: 'student',
            displayName: huData.displayName || 'Student',
          });
          if (huData.initialPlan?.planId) {
            ApiClient.setActivePlanId(huData.initialPlan.planId);
          }
          if (huData.initialPlan && Array.isArray(huData.initialPlan.courses) && huData.initialPlan.courses.length > 0) {
            sessionStorage.setItem('huInitialPlan', JSON.stringify(huData.initialPlan));
            sessionStorage.removeItem('huOfferManualUpload');
          } else if (huData.offerManualUpload || !huData.hasCachedPlan) {
            sessionStorage.removeItem('huInitialPlan');
            sessionStorage.setItem('huOfferManualUpload', '1');
          }
          showToast(currentLang === 'ar' ? 'تم تسجيل الدخول بنجاح!' : 'Signed in with password — no OTP required!');
          setTimeout(() => { window.location.href = 'student-verify.html'; }, 350);
          return;
        }
      } catch {
        // Fall through to standard /api/auth/login
      }
    }

    const data = await ApiClient.request('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email: identifier, password }),
    });

    ApiClient.setAuth(data.token, data.user);
    const role = (data.user?.role || 'student').toLowerCase();
    showToast(
      currentLang === 'ar'
        ? `مرحباً بعودتك، ${data.user?.displayName || identifier}`
        : `Welcome back, ${data.user?.displayName || identifier}!`
    );

    setTimeout(() => {
      if (role === 'admin') window.location.href = 'admin.html';
      else if (role === 'advisor') window.location.href = 'advisor.html';
      else window.location.href = 'student-verify.html';
    }, 350);
  } catch (err) {
    showMessage(err.message || 'Invalid credentials.', 'error');
  } finally {
    setLoading(false);
  }
});

forgotPasswordBtn.addEventListener('click', () => {
  showMessage(I18N[currentLang].forgotInfo, 'info');
});
