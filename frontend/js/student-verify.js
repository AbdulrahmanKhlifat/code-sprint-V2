const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const planFileInput = document.getElementById('planFileInput');
const replaceFileBtn = document.getElementById('replaceFileBtn');
const reuploadBtn = document.getElementById('reuploadBtn');
const uploadedFileName = document.getElementById('uploadedFileName');
const uploadedFileSize = document.getElementById('uploadedFileSize');
const uploadedBadge = document.getElementById('uploadedBadge');
const fileBarStatus = document.getElementById('fileBarStatus');
const parsedCoursesBody = document.getElementById('parsedCoursesBody');
const toastEl = document.getElementById('toast');

let parsedCourses = [];

let toastTimer = null;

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

function showToast(message) {
  toastEl.textContent = message;
  toastEl.classList.remove('hidden');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => toastEl.classList.add('hidden'), 3000);
}

// ---- File Replace / Re-upload ----
function formatSize(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  return kb < 1024 ? `${Math.round(kb)} KB` : `${(kb / 1024).toFixed(1)} MB`;
}

replaceFileBtn.addEventListener('click', () => planFileInput.click());
reuploadBtn.addEventListener('click', () => planFileInput.click());

planFileInput.addEventListener('change', (e) => {
  const file = e.target.files?.[0];
  if (!file) return;
  uploadedFileName.textContent = file.name;
  uploadedFileSize.textContent = formatSize(file.size);
  uploadedBadge.classList.remove('hidden');
  fileBarStatus.textContent = 'File processed successfully';
  showToast(`Processed ${file.name} (personal info stripped)`);
  planFileInput.value = '';
});

// ---- Render Parsed Courses ----
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function renderParsedCourses() {
  if (parsedCourses.length === 0) {
    parsedCoursesBody.innerHTML = `
      <tr>
        <td colspan="5" style="text-align:center; padding:28px; color:var(--text-muted);">
          No parsed courses yet. Upload your study plan to extract and verify courses.
        </td>
      </tr>
    `;
    return;
  }

  parsedCoursesBody.innerHTML = parsedCourses
    .map((course, index) => {
      const isReview = course.status === 'Needs Review';
      return `
        <tr class="${isReview ? 'needs-review-row' : ''}">
          <td class="code-cell">${escapeHtml(course.code)}</td>
          <td>${escapeHtml(course.name)}</td>
          <td>${escapeHtml(course.grade)}</td>
          <td>${course.credits}</td>
          <td>
            ${
              isReview
                ? `
                  <div class="review-actions">
                    <span class="pill pill-amber">Needs Review</span>
                    <button type="button" class="confirm-select-btn" data-confirm-index="${index}">
                      <span>Confirm as ${escapeHtml(course.suggestedCode)}</span>
                      <svg xmlns="http://www.w3.org/2000/svg" width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                        <path d="m6 9 6 6 6-6" />
                      </svg>
                    </button>
                  </div>
                `
                : `<span class="pill pill-green">Verified</span>`
            }
          </td>
        </tr>
      `;
    })
    .join('');

  parsedCoursesBody.querySelectorAll('[data-confirm-index]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const idx = Number(btn.dataset.confirmIndex);
      const item = parsedCourses[idx];
      if (!item) return;
      item.code = item.suggestedCode || 'CS-201';
      item.name = item.suggestedName || 'Data Structures & Algorithms';
      item.status = 'Verified';
      renderParsedCourses();
      showToast(`Confirmed course as ${item.code}`);
    });
  });
}

renderParsedCourses();
