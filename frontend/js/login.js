const API_BASE_URL = 'http://localhost:5129/api';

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

const savedTheme = localStorage.getItem('theme');
if (savedTheme === 'dark') {
  applyTheme(true);
}

darkModeToggle.addEventListener('click', () => {
  const isCurrentlyDark = htmlEl.classList.contains('dark');
  applyTheme(!isCurrentlyDark);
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

// ---- Login Form Submit ----
loginForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  clearMessage();

  const studentId = studentIdInput.value.trim();
  const password = passwordInput.value;

  if (!studentId || !password) {
    showMessage('Please enter both your User / Student ID and Password.', 'error');
    return;
  }

  loginBtn.disabled = true;
  loginBtn.textContent = 'Logging in...';

  try {
    const response = await fetch(`${API_BASE_URL}/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ identifier: studentId, password }),
    });

    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }

    const data = await response.json();
    if (data.token) {
      localStorage.setItem('authToken', data.token);
    }
    showMessage(`Welcome back, ${studentId}!`, 'info');
  } catch {
    showMessage(
      `Login submitted for "${studentId}". Connect POST /api/auth/login on the backend to authenticate.`,
      'info'
    );
  } finally {
    loginBtn.disabled = false;
    loginBtn.textContent = 'Log In';
  }
});

// ---- Forgot Password ----
forgotPasswordBtn.addEventListener('click', () => {
  showMessage('Password reset instructions will be sent to your registered student email.', 'info');
});
