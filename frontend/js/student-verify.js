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
const calculatedGpaEl = document.getElementById('calculatedGpa');
const printedGpaEl = document.getElementById('printedGpa');
const gpaMatchBox = document.getElementById('gpaMatchBox');
const completedHoursValue = document.getElementById('completedHoursValue');
const completedHoursBar = document.getElementById('completedHoursBar');
const completedHoursCaption = document.getElementById('completedHoursCaption');
const confirmContinueBtn = document.getElementById('confirmContinueBtn');
const toastEl = document.getElementById('toast');

let currentPlan = null;
let parsedCourses = [];
let resolvedQuestionIds = [];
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
  toastTimer = setTimeout(() => toastEl.classList.add('hidden'), 3200);
}

function formatSize(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  return kb < 1024 ? `${Math.round(kb)} KB` : `${(kb / 1024).toFixed(1)} MB`;
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function populatePlanData(plan) {
  currentPlan = plan;
  if (plan.planId) ApiClient.setActivePlanId(plan.planId);

  parsedCourses = (plan.courses || []).map((c) => ({
    id: c.id,
    code: c.matchedCatalogCode || c.rawCode || '—',
    rawCode: c.rawCode || '',
    name: c.courseName || c.reviewQuestion || '—',
    grade: c.grade || '—',
    credits: c.credits ?? 0,
    status: c.needsReview ? 'Needs Review' : 'Verified',
    courseStatus: c.status || 'passed',
    suggestedCode: (c.suggestedCatalogCodes && c.suggestedCatalogCodes[0]) || c.matchedCatalogCode || '',
  }));

  if (plan.calculatedGpa != null) calculatedGpaEl.textContent = Number(plan.calculatedGpa).toFixed(2);
  if (plan.printedGpa != null) printedGpaEl.textContent = Number(plan.printedGpa).toFixed(2);
  if (plan.calculatedGpa != null && plan.printedGpa != null && !plan.hasDiscrepancy) {
    gpaMatchBox.classList.remove('hidden');
  }

  const completed = plan.calculatedCompletedHours ?? 0;
  const total = plan.totalPlanHours ?? 132;
  const pct = total > 0 ? Math.min(100, (completed / total) * 100) : 0;
  completedHoursValue.textContent = `${completed} / ${total}`;
  completedHoursBar.style.width = `${pct.toFixed(1)}%`;
  completedHoursCaption.textContent = `${pct.toFixed(1)}% completed toward degree requirements`;

  renderParsedCourses();
}

// ---- Upload Plan (API_CONTRACT: POST /api/plans/upload) ----
replaceFileBtn.addEventListener('click', () => planFileInput.click());
reuploadBtn.addEventListener('click', () => planFileInput.click());

planFileInput.addEventListener('change', async (e) => {
  const file = e.target.files?.[0];
  if (!file) return;

  uploadedFileName.textContent = file.name;
  uploadedFileSize.textContent = formatSize(file.size);
  fileBarStatus.textContent = 'Processing & stripping PII...';

  try {
    const formData = new FormData();
    formData.append('file', file);

    const plan = await ApiClient.request('/plans/upload', {
      method: 'POST',
      body: formData,
    });

    uploadedBadge.classList.remove('hidden');
    fileBarStatus.textContent = 'File processed successfully';
    populatePlanData(plan);
    showToast(`Uploaded & parsed ${file.name} (PII stripped)`);
  } catch (err) {
    fileBarStatus.textContent = 'Upload failed';
    showToast(err.message || 'Could not upload study plan.');
  } finally {
    planFileInput.value = '';
  }
});

// ---- Render Parsed Courses ----
function getGradeStatusBadge(course) {
  const isAr = document.documentElement.lang === 'ar' || document.documentElement.dir === 'rtl';
  const status = (course.courseStatus || '').toLowerCase();
  const grade = (course.grade && course.grade !== '—') ? course.grade.toUpperCase() : '';

  if (course.status === 'Needs Review' || status === 'unreadable') {
    return { cls: 'pill-amber', label: isAr ? 'يحتاج مراجعة' : 'Needs Review' };
  }
  if (status === 'withdrawn' || grade === 'W' || grade === 'WF') {
    return { cls: 'pill-gray', label: isAr ? `منسحب (${grade || 'W'})` : `Withdrawn (${grade || 'W'})` };
  }
  if (status === 'failed' || grade === 'F' || grade === 'Z' || grade === 'U' || grade === 'NC' || grade === 'NP') {
    return { cls: 'pill-red', label: isAr ? `راسب (${grade || 'F'})` : `Failed (${grade || 'F'})` };
  }
  if (status === 'incomplete' || grade === 'I') {
    return { cls: 'pill-amber', label: isAr ? 'غير مكتمل (I)' : 'Incomplete (I)' };
  }
  if (status === 'in_progress' || grade === 'IP' || grade === 'تدرس') {
    return { cls: 'pill-blue', label: isAr ? 'قيد الدراسة (IP)' : 'In Progress (IP)' };
  }
  return { cls: 'pill-green', label: isAr ? 'ناجح' : 'Passed' };
}

function renderParsedCourses() {
  if (parsedCourses.length === 0) {
    const emptyMsg = window.I18n
      ? window.I18n.t('sv_empty_courses')
      : 'No parsed courses yet. Upload your study plan to extract and verify courses.';
    parsedCoursesBody.innerHTML = `
      <tr>
        <td colspan="5" style="text-align:center; padding:28px; color:var(--text-muted);">
          ${escapeHtml(emptyMsg)}
        </td>
      </tr>
    `;
    return;
  }

  parsedCoursesBody.innerHTML = parsedCourses
    .map((course, index) => {
      const isReview = course.status === 'Needs Review' || course.courseStatus === 'unreadable';
      const badge = getGradeStatusBadge(course);
      const hasSuggestion = Boolean(course.suggestedCode);
      return `
        <tr class="${isReview ? 'needs-review-row' : ''}">
          <td class="code-cell"><span dir="ltr" class="grade-ltr">${escapeHtml(course.code)}</span></td>
          <td>${escapeHtml(course.name)}</td>
          <td><span dir="ltr" class="grade-ltr">${escapeHtml(course.grade)}</span></td>
          <td>${course.credits}</td>
          <td>
            ${
              isReview
                ? `
                  <div class="review-actions">
                    <span class="pill ${badge.cls}">${escapeHtml(badge.label)}</span>
                    ${
                      course.courseStatus !== 'unreadable'
                        ? `<button type="button" class="confirm-select-btn" data-confirm-index="${index}">
                             <span>${hasSuggestion ? `Confirm as ${escapeHtml(course.suggestedCode)}` : 'Acknowledge Row'}</span>
                           </button>`
                        : ''
                    }
                  </div>
                `
                : `<span class="pill ${badge.cls}">${escapeHtml(badge.label)}</span>`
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
      item.code = item.suggestedCode || item.code;
      item.status = 'Resolved';
      if (currentPlan?.questions) {
        currentPlan.questions
          .filter((q) => q.courseRowId === item.id)
          .forEach((q) => {
            if (!resolvedQuestionIds.includes(q.questionId)) {
              resolvedQuestionIds.push(q.questionId);
            }
          });
      }
      renderParsedCourses();
      showToast(`Confirmed course as ${item.code}`);
    });
  });
}

// ---- Confirm Plan Gate (API_CONTRACT: PUT /api/plans/{planId}/confirm) ----
confirmContinueBtn.addEventListener('click', async (event) => {
  const planId = currentPlan?.planId || ApiClient.getActivePlanId();
  if (!planId) return;

  const unresolved = parsedCourses.some((c) => c.status === 'Needs Review');
  if (unresolved) {
    event.preventDefault();
    showToast('Please resolve all "Needs Review" courses before confirming.');
    return;
  }

  event.preventDefault();
  try {
    await ApiClient.request(`/plans/${planId}/confirm`, {
      method: 'PUT',
      body: JSON.stringify({
        confirmedGpa: currentPlan?.calculatedGpa ?? 0,
        confirmedCompletedHours: currentPlan?.calculatedCompletedHours ?? 0,
        courses: parsedCourses.map((c) => ({
          id: c.id,
          matchedCatalogCode: c.code,
          grade: c.grade === '—' ? null : c.grade,
          status: c.courseStatus,
        })),
        resolvedQuestionIds,
      }),
    });
    window.location.href = 'student-eligible.html';
  } catch (err) {
    showToast(err.message || 'Could not confirm study plan.');
  }
});

// ---- Load existing plan if present ----
async function loadExistingPlan() {
  const planId = ApiClient.getActivePlanId();
  if (!planId || !ApiClient.getToken()) return;
  try {
    const plan = await ApiClient.request(`/plans/${planId}`, { method: 'GET' });
    uploadedBadge.classList.remove('hidden');
    fileBarStatus.textContent = 'File processed successfully';
    populatePlanData(plan);
  } catch {
    // No active plan loaded yet
  }
}

document.addEventListener('app:languageChanged', () => renderParsedCourses());

renderParsedCourses();
loadExistingPlan();
