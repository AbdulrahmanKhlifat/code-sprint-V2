const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const loginForm = document.getElementById('loginForm');
const studentIdInput = document.getElementById('studentId');
const passwordInput = document.getElementById('password');
const togglePasswordBtn = document.getElementById('togglePassword');
const eyeOpenIcon = document.getElementById('eyeOpenIcon');
const eyeClosedIcon = document.getElementById('eyeClosedIcon');
const loginBtn = document.getElementById('loginBtn');
const forgotPasswordBtn = document.getElementById('forgotPasswordBtn');
const formMessage = document.getElementById('formMessage');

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

// ---- Password Visibility Toggle ----
togglePasswordBtn.addEventListener('click', () => {
  const isPassword = passwordInput.type === 'password';
  passwordInput.type = isPassword ? 'text' : 'password';
  togglePasswordBtn.setAttribute('aria-label', isPassword ? 'Hide password' : 'Show password');
  eyeOpenIcon.classList.toggle('hidden', isPassword);
  eyeClosedIcon.classList.toggle('hidden', !isPassword);
});

// ---- Helper: Show Feedback Message ----
function showMessage(text, type) {
  formMessage.textContent = text;
  formMessage.className = `form-message ${type}`;
}

function clearMessage() {
  formMessage.textContent = '';
  formMessage.className = 'form-message hidden';
}

// ---- Login Form Submit (API_CONTRACT: POST /api/auth/login) ----
loginForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  clearMessage();

  const email = studentIdInput.value.trim();
  const password = passwordInput.value;

  if (!email || !password) {
    showMessage('Please enter both your Email / Student ID and Password.', 'error');
    return;
  }

  loginBtn.disabled = true;
  loginBtn.textContent = 'Logging in...';

  try {
    const data = await ApiClient.request('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password }),
    });

    ApiClient.setAuth(data.token, data.user);
    const role = (data.user?.role || 'student').toLowerCase();
    showMessage(`Welcome back, ${data.user?.displayName || email}! Redirecting...`, 'info');

    setTimeout(() => {
      if (role === 'admin') {
        window.location.href = 'admin.html';
      } else if (role === 'advisor') {
        window.location.href = 'advisor.html';
      } else {
        window.location.href = 'student-verify.html';
      }
    }, 350);
  } catch (err) {
    showMessage(err.message || 'Invalid email or password.', 'error');
  } finally {
    loginBtn.disabled = false;
    loginBtn.textContent = 'Log In';
  }
});

// ---- Forgot Password ----
forgotPasswordBtn.addEventListener('click', () => {
  showMessage('Password reset instructions will be sent to your registered student email.', 'info');
});
