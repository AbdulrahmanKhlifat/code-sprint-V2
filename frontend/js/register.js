const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const langToggle = document.getElementById('langToggle');
const step1Pill = document.getElementById('step1Pill');
const step2Pill = document.getElementById('step2Pill');
const stepConnector = document.getElementById('stepConnector');
const step1Card = document.getElementById('step1Card');
const step2Card = document.getElementById('step2Card');

const registerForm = document.getElementById('registerForm');
const fullNameInput = document.getElementById('fullName');
const universityIdInput = document.getElementById('universityId');
const mobileNumberInput = document.getElementById('mobileNumber');
const regPasswordInput = document.getElementById('regPassword');
const confirmPasswordInput = document.getElementById('confirmPassword');
const step1Message = document.getElementById('step1Message');
const sendOtpBtn = document.getElementById('sendOtpBtn');
const sendOtpSpinner = document.getElementById('sendOtpSpinner');
const sendOtpLabel = document.getElementById('sendOtpLabel');

const otpForm = document.getElementById('otpForm');
const otpDigits = Array.from(document.querySelectorAll('.otp-digit'));
const otpSubtitle = document.getElementById('otpSubtitle');
const resendOtpBtn = document.getElementById('resendOtpBtn');
const step2Message = document.getElementById('step2Message');
const verifyOtpBtn = document.getElementById('verifyOtpBtn');
const verifyOtpSpinner = document.getElementById('verifyOtpSpinner');
const verifyOtpLabel = document.getElementById('verifyOtpLabel');
const backToStep1Btn = document.getElementById('backToStep1Btn');
const toastContainer = document.getElementById('toastContainer');

const I18N = {
  en: {
    brandName: 'Smart Registration Advisor',
    brandSub: 'Academic Schedule & Guide Assistant',
    darkMode: 'Dark Mode',
    step1Label: '1. Account Details',
    step1Done: '✓ 1. Account Details',
    step2Label: '2. One-Time OTP',
    createTitle: 'Create Student Account',
    createSubtitle: 'Link your university account once with SMS OTP, then log in with password only.',
    fullNameLabel: 'Full Name',
    studentIdLabel: 'University Student ID',
    mobileLabel: 'Registered Mobile',
    passwordLabel: 'Password',
    confirmPasswordLabel: 'Confirm Password',
    continueOtp: 'Continue & Send One-Time OTP',
    sendingOtp: 'Sending One-Time OTP...',
    alreadyHaveAccount: 'Already have an account?',
    logIn: 'Log In',
    otpTitle: 'Verify One-Time OTP',
    didntReceive: "Didn't receive the code?",
    resendNow: 'Resend OTP',
    verifyAndSync: 'Verify & Sync My Study Plan',
    verifying: 'Verifying & syncing plan...',
    encryptedNotice: 'Encrypted & Private: Your HU session key is AES-256 encrypted and your plan & student ID are hidden from admins.',
    editMobile: '← Edit student ID or mobile number',
    privacyBadge: 'Zero PII sent to AI · Student plans are private and hidden from admins',
    errRequired: 'Please complete all fields to continue.',
    errPasswordLen: 'Password must be at least 6 characters.',
    errPasswordMatch: 'Passwords do not match.',
    errOtpLen: 'Please enter the full 6-digit OTP code.',
  },
  ar: {
    brandName: 'المرشد الذكي للتسجيل',
    brandSub: 'مساعد الجدول الدراسي ودليل التسجيل',
    darkMode: 'الوضع الداكن',
    step1Label: '1. بيانات الحساب',
    step1Done: '✓ 1. بيانات الحساب',
    step2Label: '2. رمز التحقق لمرة واحدة',
    createTitle: 'إنشاء حساب طالب',
    createSubtitle: 'اربط حسابك الجامعي مرة واحدة عبر رمز SMS، ثم سجّل الدخول بكلمة المرور فقط.',
    fullNameLabel: 'الاسم الكامل',
    studentIdLabel: 'الرقم الجامعي',
    mobileLabel: 'رقم الهاتف المسجل',
    passwordLabel: 'كلمة المرور',
    confirmPasswordLabel: 'تأكيد كلمة المرور',
    continueOtp: 'متابعة وإرسال رمز التحقق لمرة واحدة',
    sendingOtp: 'جارٍ إرسال رمز التحقق...',
    alreadyHaveAccount: 'لديك حساب بالفعل؟',
    logIn: 'تسجيل الدخول',
    otpTitle: 'تأكيد رمز التحقق لمرة واحدة',
    didntReceive: 'لم يصلك الرمز؟',
    resendNow: 'إعادة إرسال الرمز',
    verifyAndSync: 'تأكيد ومزامنة خطتي الدراسية',
    verifying: 'جارٍ التحقق ومزامنة الخطة...',
    encryptedNotice: 'مشفر وخاص: مفتاح جلستك مشفر بـ AES-256 وخطتك الدراسية ورقمك الجامعي مخفيان عن المشرفين.',
    editMobile: 'تعديل الرقم الجامعي أو رقم الهاتف →',
    privacyBadge: 'لا تُرسل بياناتك الشخصية للذكاء الاصطناعي · خطتك الدراسية مخفية عن المشرفين',
    errRequired: 'يرجى تعبئة جميع الحقول للمتابعة.',
    errPasswordLen: 'يجب أن تكون كلمة المرور 6 أحرف على الأقل.',
    errPasswordMatch: 'كلمتا المرور غير متطابقتين.',
    errOtpLen: 'يرجى إدخال رمز التحقق المكون من 6 أرقام.',
  },
};

let currentLang = localStorage.getItem('lang') === 'ar' ? 'ar' : 'en';
let currentStep = 1;
let pendingStudent = null;
let countdownTimer = null;
let secondsLeft = 60;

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
  if (currentStep === 2) {
    step1Pill.textContent = dict.step1Done;
    updateOtpSubtitle();
  }
}

applyLanguage(currentLang);
langToggle.addEventListener('click', () => applyLanguage(currentLang === 'en' ? 'ar' : 'en'));

// ---- Dark Mode ----
function applyTheme(isDark) {
  htmlEl.classList.toggle('dark', isDark);
  darkModeToggle.setAttribute('aria-checked', String(isDark));
  localStorage.setItem('theme', isDark ? 'dark' : 'light');
}

if (localStorage.getItem('theme') === 'dark') applyTheme(true);
darkModeToggle.addEventListener('click', () => applyTheme(!htmlEl.classList.contains('dark')));

// ---- Password visibility toggles ----
document.querySelectorAll('[data-toggle-target]').forEach((btn) => {
  btn.addEventListener('click', () => {
    const input = document.getElementById(btn.getAttribute('data-toggle-target'));
    if (input) input.type = input.type === 'password' ? 'text' : 'password';
  });
});

// ---- Helpers ----
function showMsg(el, text, type) {
  el.textContent = text;
  el.className = `form-message ${type}`;
}

function clearMsg(el) {
  el.textContent = '';
  el.className = 'form-message hidden';
}

function showToast(text) {
  const toast = document.createElement('div');
  toast.className = 'toast';
  toast.textContent = text;
  toastContainer.appendChild(toast);
  setTimeout(() => toast.remove(), 3200);
}

function maskMobile(mob) {
  const clean = mob.replace(/\s+/g, '');
  if (clean.length < 6) return clean;
  return `${clean.slice(0, 3)} ••• ${clean.slice(-4)}`;
}

function updateOtpSubtitle() {
  const masked = pendingStudent ? maskMobile(pendingStudent.mobile) : '079 ••• 4567';
  otpSubtitle.textContent =
    currentLang === 'ar'
      ? `أدخل رمز التحقق المكون من 6 أرقام المرسل إلى ${masked}. لن يُطلب منك الرمز مجدداً.`
      : `Enter the 6-digit SMS code sent to ${masked}. You will never be asked for an OTP again.`;
}

function goToStep(step) {
  currentStep = step;
  if (step === 1) {
    step1Card.classList.remove('hidden');
    step2Card.classList.add('hidden');
    step1Pill.className = 'step-pill active';
    step1Pill.textContent = I18N[currentLang].step1Label;
    step2Pill.className = 'step-pill';
    stepConnector.className = 'step-line';
    clearInterval(countdownTimer);
  } else {
    step1Card.classList.add('hidden');
    step2Card.classList.remove('hidden');
    step1Pill.className = 'step-pill done';
    step1Pill.textContent = I18N[currentLang].step1Done;
    step2Pill.className = 'step-pill active';
    stepConnector.className = 'step-line active';
    updateOtpSubtitle();
    otpDigits.forEach((d) => { d.value = ''; });
    otpDigits[0].focus();
    startResendCountdown(60);
  }
}

function startResendCountdown(seconds) {
  clearInterval(countdownTimer);
  secondsLeft = seconds;
  resendOtpBtn.disabled = true;

  const render = () => {
    const mm = String(Math.floor(secondsLeft / 60)).padStart(2, '0');
    const ss = String(secondsLeft % 60).padStart(2, '0');
    resendOtpBtn.textContent =
      currentLang === 'ar' ? `إعادة الإرسال خلال ${mm}:${ss}` : `Resend in ${mm}:${ss}`;
  };

  render();
  countdownTimer = setInterval(() => {
    secondsLeft--;
    if (secondsLeft <= 0) {
      clearInterval(countdownTimer);
      resendOtpBtn.disabled = false;
      resendOtpBtn.textContent = I18N[currentLang].resendNow;
    } else {
      render();
    }
  }, 1000);
}

// ---- OTP 6-Box Auto-Advance & Paste ----
otpDigits.forEach((input, idx) => {
  input.addEventListener('input', (e) => {
    const val = e.target.value.replace(/\D/g, '');
    e.target.value = val.slice(-1);
    if (e.target.value && idx < otpDigits.length - 1) {
      otpDigits[idx + 1].focus();
    }
  });

  input.addEventListener('keydown', (e) => {
    if (e.key === 'Backspace' && !input.value && idx > 0) {
      otpDigits[idx - 1].focus();
    }
  });

  input.addEventListener('paste', (e) => {
    const pasted = (e.clipboardData?.getData('text') || '').replace(/\D/g, '').slice(0, 6);
    if (!pasted) return;
    e.preventDefault();
    pasted.split('').forEach((ch, i) => {
      if (otpDigits[i]) otpDigits[i].value = ch;
    });
    otpDigits[Math.min(pasted.length, 5)].focus();
  });
});

// ---- Step 1 Submit: POST /api/hu/register/start ----
registerForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  clearMsg(step1Message);

  const displayName = fullNameInput.value.trim();
  const studentNumber = universityIdInput.value.trim();
  const mobile = mobileNumberInput.value.replace(/\s+/g, '');
  const password = regPasswordInput.value;
  const confirm = confirmPasswordInput.value;

  if (!displayName || !studentNumber || !mobile || !password || !confirm) {
    showMsg(step1Message, I18N[currentLang].errRequired, 'error');
    return;
  }
  if (password.length < 6) {
    showMsg(step1Message, I18N[currentLang].errPasswordLen, 'error');
    return;
  }
  if (password !== confirm) {
    showMsg(step1Message, I18N[currentLang].errPasswordMatch, 'error');
    return;
  }

  sendOtpBtn.disabled = true;
  sendOtpSpinner.classList.remove('hidden');
  sendOtpLabel.textContent = I18N[currentLang].sendingOtp;

  try {
    await ApiClient.request('/hu/register/start', {
      method: 'POST',
      body: JSON.stringify({ studentNumber, mobile, password, displayName }),
    });

    pendingStudent = { displayName, studentNumber, mobile, password };
    showToast(currentLang === 'ar' ? 'تم إرسال رمز التحقق بنجاح!' : 'One-Time OTP sent to your phone!');
    goToStep(2);
  } catch (err) {
    showMsg(step1Message, err.message || 'Could not send OTP. Please check your student ID and mobile.', 'error');
  } finally {
    sendOtpBtn.disabled = false;
    sendOtpSpinner.classList.add('hidden');
    sendOtpLabel.textContent = I18N[currentLang].continueOtp;
  }
});

// ---- Step 2 Submit: POST /api/hu/register/verify ----
otpForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  clearMsg(step2Message);

  const otp = otpDigits.map((d) => d.value.trim()).join('');
  if (otp.length !== 6) {
    showMsg(step2Message, I18N[currentLang].errOtpLen, 'error');
    return;
  }

  verifyOtpBtn.disabled = true;
  verifyOtpSpinner.classList.remove('hidden');
  verifyOtpLabel.textContent = I18N[currentLang].verifying;

  try {
    const data = await ApiClient.request('/hu/register/verify', {
      method: 'POST',
      body: JSON.stringify({ studentNumber: pendingStudent.studentNumber, otp }),
    });

    if (data?.sessionToken || data?.authToken) {
      if (data.sessionToken) {
        localStorage.setItem('huSessionToken', data.sessionToken);
      }
      ApiClient.setAuth(data.authToken || data.sessionToken, {
        id: data.studentId,
        role: 'student',
        displayName: data.displayName || pendingStudent.displayName,
      });
      if (data.initialPlan?.planId) {
        ApiClient.setActivePlanId(data.initialPlan.planId);
      }
      if (data.initialPlan && Array.isArray(data.initialPlan.courses) && data.initialPlan.courses.length > 0) {
        sessionStorage.setItem('huInitialPlan', JSON.stringify(data.initialPlan));
        sessionStorage.removeItem('huOfferManualUpload');
      } else if (data.offerManualUpload || !data.hasCachedPlan) {
        sessionStorage.removeItem('huInitialPlan');
        sessionStorage.setItem('huOfferManualUpload', '1');
      }
    }

    showToast(
      data?.offerManualUpload
        ? (currentLang === 'ar'
            ? 'تم تفعيل حسابك! لم تظهر الخطة تلقائياً — يمكنك رفعها يدوياً في الصفحة التالية.'
            : 'Account verified! Online plan did not appear — you can upload it manually next.')
        : (currentLang === 'ar'
            ? 'تم تفعيل حسابك ومزامنة خطتك الدراسية!'
            : 'Account verified & study plan synced!')
    );
    setTimeout(() => { window.location.href = 'student-verify.html'; }, 450);
  } catch (err) {
    showMsg(step2Message, err.message || 'Invalid or expired OTP code.', 'error');
  } finally {
    verifyOtpBtn.disabled = false;
    verifyOtpSpinner.classList.add('hidden');
    verifyOtpLabel.textContent = I18N[currentLang].verifyAndSync;
  }
});

resendOtpBtn.addEventListener('click', async () => {
  if (!pendingStudent) return;
  clearMsg(step2Message);
  try {
    await ApiClient.request('/hu/register/start', {
      method: 'POST',
      body: JSON.stringify(pendingStudent),
    });
    showToast(currentLang === 'ar' ? 'تمت إعادة إرسال رمز التحقق.' : 'OTP resent to your mobile.');
    startResendCountdown(60);
  } catch (err) {
    showMsg(step2Message, err.message || 'Please wait before requesting another OTP.', 'error');
  }
});

backToStep1Btn.addEventListener('click', () => goToStep(1));
