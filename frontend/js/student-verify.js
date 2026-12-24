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
const huAutoSyncBar = document.getElementById('huAutoSyncBar');
const huTogglePlanViewBtn = document.getElementById('huTogglePlanViewBtn');
const huOpenPlanTabBtn = document.getElementById('huOpenPlanTabBtn');
const huRefreshSessionBtn = document.getElementById('huRefreshSessionBtn');
const huSyncStatusMsg = document.getElementById('huSyncStatusMsg');
const huPlanViewerWrap = document.getElementById('huPlanViewerWrap');
const huPlanPdfFrame = document.getElementById('huPlanPdfFrame');
const manualUploadFallbackBanner = document.getElementById('manualUploadFallbackBanner');
const fallbackBannerMessage = document.getElementById('fallbackBannerMessage');
const fallbackUploadBtn = document.getElementById('fallbackUploadBtn');
const manualUploadBar = document.getElementById('manualUploadBar');

const VALID_GRADES = [
  'A', 'A-', 'B+', 'B', 'B-', 'C+', 'C', 'C-',
  'D+', 'D', 'D-', 'F', 'W', 'WF', 'Z', 'I', 'IP', 'P',
];
const CREDIT_OPTIONS = [1, 2, 3, 4, 6];

const GRADE_POINTS = {
  'A+': 4.0, A: 4.0, 'A-': 3.7,
  'B+': 3.3, B: 3.0, 'B-': 2.7,
  'C+': 2.3, C: 2.0, 'C-': 1.7,
  'D+': 1.3, D: 1.0, 'D-': 0.7,
  F: 0.0, Z: 0.0,
};

let currentPlan = null;
let parsedCourses = [];
let resolvedQuestionIds = [];
let toastTimer = null;
let cachedHuPdfBlobUrl = null;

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
  div.textContent = String(text ?? '');
  return div.innerHTML;
}

function isArabicUi() {
  return document.documentElement.lang === 'ar' || document.documentElement.dir === 'rtl';
}

function normalizeGradeForDropdown(rawGrade, courseStatus) {
  if (!rawGrade || rawGrade === '—') return '';
  const g = rawGrade.trim();
  if (g === 'تدرس' || courseStatus === 'in_progress') return 'IP';
  const upper = g.toUpperCase();
  if (upper === 'A+') return 'A+';
  return VALID_GRADES.includes(upper) ? upper : '';
}

function deriveStatusFromGrade(grade) {
  const g = (grade || '').trim().toUpperCase();
  if (!g) return 'unreadable';
  if (g === 'W' || g === 'WF') return 'withdrawn';
  if (g === 'F' || g === 'Z' || g === 'U' || g === 'NC' || g === 'NP') return 'failed';
  if (g === 'I') return 'incomplete';
  if (g === 'IP' || g === 'تدرس') return 'in_progress';
  if (g === 'P' || GRADE_POINTS[g] >= 0.7) return 'passed';
  return 'unreadable';
}

function updateSummaryCards(useRecalculated = false) {
  if (!currentPlan) return;

  let calcGpa = currentPlan.calculatedGpa ?? 0;
  let completed = currentPlan.calculatedCompletedHours ?? 0;

  if (useRecalculated && parsedCourses.length > 0) {
    let totalPoints = 0;
    let gpaHours = 0;
    let compHours = 0;

    parsedCourses.forEach((c) => {
      const cr = Number(c.credits) || 0;
      const st = (c.courseStatus || '').toLowerCase();
      const g = (c.grade || '').trim().toUpperCase();

      if (st === 'in_progress' || st === 'withdrawn' || st === 'incomplete' || st === 'unreadable') {
        if (st === 'in_progress' && c.isRepeated && Array.isArray(c.previousAttempts) && c.previousAttempts.includes('F')) {
          gpaHours += cr;
        }
        return;
      }
      if (st === 'passed') {
        compHours += cr;
      }
      if (g === 'P') return;
      if (Object.prototype.hasOwnProperty.call(GRADE_POINTS, g)) {
        totalPoints += GRADE_POINTS[g] * cr;
        gpaHours += cr;
      }
    });

    calcGpa = gpaHours > 0 ? Math.round((totalPoints / gpaHours) * 100) / 100 : 0;
    completed = compHours;
  }

  calculatedGpaEl.textContent = Number(calcGpa).toFixed(2);
  if (currentPlan.printedGpa != null) {
    printedGpaEl.textContent = Number(currentPlan.printedGpa).toFixed(2);
    const matches = Math.abs(Number(calcGpa) - Number(currentPlan.printedGpa)) <= 0.02;
    gpaMatchBox.classList.toggle('hidden', !matches);
  }

  const total = currentPlan.totalPlanHours ?? 132;
  const pct = total > 0 ? Math.min(100, (completed / total) * 100) : 0;
  completedHoursValue.textContent = `${completed} / ${total}`;
  completedHoursBar.style.width = `${pct.toFixed(1)}%`;
  completedHoursCaption.textContent = `${pct.toFixed(1)}% completed toward degree requirements`;
}

function showManualUploadFallback(customMessage) {
  if (!manualUploadFallbackBanner) return;
  const isAr = isArabicUi();
  if (fallbackBannerMessage) {
    fallbackBannerMessage.textContent =
      customMessage ||
      (isAr
        ? 'لم تظهر خطتك الدراسية إلكترونياً من بوابة الجامعة. يمكنك رفع ملف الخطة الدراسية (PDF أو صورة PNG/JPG) يدوياً أدناه.'
        : 'Your online study plan did not appear from the HU portal. You can upload your study plan PDF or image (PNG / JPG) manually below.');
  }
  manualUploadFallbackBanner.classList.remove('hidden');
  manualUploadBar?.classList.add('upload-highlight');
}

function hideManualUploadFallback() {
  manualUploadFallbackBanner?.classList.add('hidden');
  manualUploadBar?.classList.remove('upload-highlight');
  sessionStorage.removeItem('huOfferManualUpload');
}

function setHuSyncStatus(text, isError = false) {
  if (!huSyncStatusMsg) return;
  if (!text) {
    huSyncStatusMsg.textContent = '';
    huSyncStatusMsg.className = 'hu-sync-status hidden';
    return;
  }
  huSyncStatusMsg.textContent = text;
  huSyncStatusMsg.className = `hu-sync-status ${isError ? 'error' : 'ok'}`;
}

function populatePlanData(plan) {
  currentPlan = plan;
  resolvedQuestionIds = [];
  if (plan.planId) ApiClient.setActivePlanId(plan.planId);

  parsedCourses = (plan.courses || []).map((c) => {
    const needsReview = Boolean(c.needsReview) || (c.status || '').toLowerCase() === 'unreadable';
    const displayGrade = c.grade === 'تدرس' ? 'IP' : (c.grade || '—');
    return {
      id: c.id,
      code: c.matchedCatalogCode || c.rawCode || '—',
      rawCode: c.rawCode || '',
      name: c.courseName || '—',
      grade: displayGrade,
      credits: c.credits ?? 3,
      status: needsReview ? 'Needs Review' : 'Verified',
      courseStatus: c.status || 'passed',
      isRepeated: Boolean(c.isRepeated),
      previousAttempts: c.previousAttempts || [],
      suggestedCode: (c.suggestedCatalogCodes && c.suggestedCatalogCodes[0]) || c.matchedCatalogCode || '',
      reviewQuestion: c.reviewQuestion || '',
      reviewQuestionAr: c.reviewQuestionAr || '',
      isEditing: needsReview,
      acknowledged: !needsReview,
    };
  });

  if (parsedCourses.length > 0) {
    hideManualUploadFallback();
  }

  updateSummaryCards(false);
  renderParsedCourses();
}

// ---- Upload Plan (API_CONTRACT: POST /api/plans/upload) ----
replaceFileBtn.addEventListener('click', () => planFileInput.click());
reuploadBtn.addEventListener('click', () => planFileInput.click());
fallbackUploadBtn?.addEventListener('click', () => {
  manualUploadBar?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  planFileInput.click();
});

// ---- Automatic HU Academic Progress Sync (uses StudentNumber + Footer auto-captured from HU OTP response) ----
async function handleOnlineHuPlanResult(res, sourceLabel) {
  const isAr = isArabicUi();
  if (res?.success && res.plan && Array.isArray(res.plan.courses) && res.plan.courses.length > 0) {
    uploadedFileName.textContent = sourceLabel;
    uploadedFileSize.textContent = isAr ? 'مزامنة إلكترونية · بوابة الجامعة' : 'Online HU Academic Progress PDF';
    uploadedBadge.classList.remove('hidden');
    fileBarStatus.textContent = isAr ? 'تم جلب الخطة وتحليلها إلكترونياً' : 'Fetched & parsed online successfully';
    setHuSyncStatus(isAr ? (res.messageAr || res.message) : (res.message || res.messageAr), false);
    populatePlanData(res.plan);
    showToast(isAr ? 'تم جلب الخطة الدراسية إلكترونياً بنجاح!' : 'Academic plan synced online successfully!');
    return true;
  }

  const fallbackMsg = isAr
    ? (res?.messageAr || res?.message)
    : (res?.message || res?.messageAr);
  setHuSyncStatus(fallbackMsg || '', true);
  showManualUploadFallback(fallbackMsg);
  return false;
}

async function fetchOfficialHuPlanPdfBlobUrl(forceReload = false) {
  if (cachedHuPdfBlobUrl && !forceReload) return cachedHuPdfBlobUrl;

  const huSession = localStorage.getItem('huSessionToken');
  const token = ApiClient.getToken();
  if (!huSession && !token) return null;

  const headers = {};
  if (token) headers.Authorization = `Bearer ${token}`;
  if (huSession) headers['X-Hu-Session'] = huSession;

  const resp = await fetch(`${ApiClient.getBaseUrl()}/hu/my-plan/pdf`, {
    method: 'GET',
    headers,
  });
  if (!resp.ok) return null;

  const blob = await resp.blob();
  if (cachedHuPdfBlobUrl) URL.revokeObjectURL(cachedHuPdfBlobUrl);
  cachedHuPdfBlobUrl = URL.createObjectURL(blob);
  huOpenPlanTabBtn?.classList.remove('hidden');
  return cachedHuPdfBlobUrl;
}

async function openOfficialHuPlanPreview(forceReload = false) {
  const isAr = isArabicUi();
  if (!huPlanViewerWrap || !huPlanPdfFrame) return false;

  try {
    setHuSyncStatus(isAr ? 'جارٍ تحميل صفحة الخطة الرسمية من الجامعة...' : 'Loading official HU plan page...', false);
    const url = await fetchOfficialHuPlanPdfBlobUrl(forceReload);
    if (!url) {
      setHuSyncStatus(
        isAr ? 'تعذر عرض ملف الخطة الرسمي حالياً — يمكنك رفع ملفك يدوياً أدناه.' : 'Official HU plan PDF is currently unavailable — you can upload manually below.',
        true
      );
      return false;
    }

    huPlanPdfFrame.src = url;
    huPlanViewerWrap.classList.remove('hidden');
    if (huTogglePlanViewBtn) {
      huTogglePlanViewBtn.textContent = isAr ? 'إخفاء صفحة الخطة الرسمية' : 'Hide Official Plan Page';
    }
    setHuSyncStatus('', false);
    return true;
  } catch {
    return false;
  }
}

huTogglePlanViewBtn?.addEventListener('click', async () => {
  if (!huPlanViewerWrap) return;
  const isAr = isArabicUi();
  const isHidden = huPlanViewerWrap.classList.contains('hidden');
  if (!isHidden) {
    huPlanViewerWrap.classList.add('hidden');
    huTogglePlanViewBtn.textContent = isAr ? 'عرض صفحة الخطة الرسمية' : 'View Official Plan Page';
    return;
  }
  await openOfficialHuPlanPreview(false);
});

huOpenPlanTabBtn?.addEventListener('click', async () => {
  const url = await fetchOfficialHuPlanPdfBlobUrl(false);
  if (url) window.open(url, '_blank', 'noopener,noreferrer');
});

huRefreshSessionBtn?.addEventListener('click', async () => {
  const huSession = localStorage.getItem('huSessionToken');
  if (!huSession && !ApiClient.getToken()) return;
  const isAr = isArabicUi();
  huRefreshSessionBtn.disabled = true;
  setHuSyncStatus(isAr ? 'جارٍ تحديث الخطة إلكترونياً من بوابة الجامعة...' : 'Refreshing plan online from HU portal...', false);

  try {
    const headers = huSession ? { 'X-Hu-Session': huSession } : {};
    const res = await ApiClient.request('/hu/my-plan/refresh', {
      method: 'POST',
      headers,
    });
    const ok = await handleOnlineHuPlanResult(res, 'HU Online Study Plan');
    if (ok) {
      await openOfficialHuPlanPreview(true);
    }
  } catch (err) {
    const payload = err?.payload;
    const msg = isAr
      ? (payload?.messageAr || err.message)
      : (payload?.message || err.message);
    setHuSyncStatus(msg, true);
    showManualUploadFallback(msg);
  } finally {
    huRefreshSessionBtn.disabled = false;
  }
});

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

// ---- Status Badges & Flagging Reason ----
function getGradeStatusBadge(course) {
  const isAr = isArabicUi();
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

function getReviewReasonText(course) {
  const isAr = isArabicUi();
  if (isAr && course.reviewQuestionAr) return course.reviewQuestionAr;
  if (!isAr && course.reviewQuestion) return course.reviewQuestion;
  if (course.courseStatus === 'unreadable') {
    return isAr ? 'علامة غير واضحة — يرجى اختيار العلامة الصحيحة' : 'Unreadable grade — please select a valid grade';
  }
  if (course.status === 'Needs Review') {
    return isAr ? 'رمز المادة غير موجود بالكتالوج — عدّل أو اعتمد الصف' : 'Course code not found in active catalog — edit or save to acknowledge';
  }
  return '';
}

function buildGradeOptionsHtml(currentGrade, courseStatus) {
  const selected = normalizeGradeForDropdown(currentGrade, courseStatus);
  const options = [];
  if (!selected) {
    options.push(`<option value="" selected disabled>—</option>`);
  }
  if (selected === 'A+') {
    options.push(`<option value="A+" selected>A+</option>`);
  }
  VALID_GRADES.forEach((g) => {
    options.push(`<option value="${g}" ${g === selected ? 'selected' : ''}>${g}</option>`);
  });
  return options.join('');
}

function buildCreditsOptionsHtml(currentCredits) {
  const num = Number(currentCredits);
  const opts = [...CREDIT_OPTIONS];
  if (!Number.isNaN(num) && !opts.includes(num)) {
    opts.unshift(num);
  }
  return opts
    .map((cr) => `<option value="${cr}" ${cr === num ? 'selected' : ''}>${cr}</option>`)
    .join('');
}

// ---- Render Parsed Courses (with Inline Editing) ----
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

  const isAr = isArabicUi();
  const saveLabel = isAr ? 'اعتماد' : 'Save';
  const editLabel = isAr ? 'تعديل' : 'Edit';

  parsedCoursesBody.innerHTML = parsedCourses
    .map((course, index) => {
      const isReview = course.status === 'Needs Review' || course.courseStatus === 'unreadable';
      const isEditing = Boolean(course.isEditing);
      const badge = getGradeStatusBadge(course);
      const reason = getReviewReasonText(course);

      if (isEditing) {
        const defaultCode = course.suggestedCode || (course.code !== '—' ? course.code : course.rawCode);
        return `
          <tr class="${isReview ? 'needs-review-row' : ''}" data-row-index="${index}">
            <td class="code-cell">
              <input
                type="text"
                dir="ltr"
                class="inline-edit-input code-input"
                data-edit-code="${index}"
                value="${escapeHtml(defaultCode)}"
                aria-label="Course Code"
              />
            </td>
            <td>
              <div>${escapeHtml(course.name)}</div>
              ${reason ? `<div class="review-reason-hint" title="${escapeHtml(reason)}">${escapeHtml(reason)}</div>` : ''}
            </td>
            <td>
              <select
                dir="ltr"
                class="inline-edit-select grade-select"
                data-edit-grade="${index}"
                aria-label="Grade"
              >
                ${buildGradeOptionsHtml(course.grade, course.courseStatus)}
              </select>
            </td>
            <td>
              <select
                dir="ltr"
                class="inline-edit-select credits-select"
                data-edit-credits="${index}"
                aria-label="Credits"
              >
                ${buildCreditsOptionsHtml(course.credits)}
              </select>
            </td>
            <td>
              <div class="review-actions-col">
                <div class="review-actions">
                  <span class="pill ${badge.cls}" title="${escapeHtml(reason)}">${escapeHtml(badge.label)}</span>
                  <button type="button" class="confirm-select-btn" data-save-index="${index}">
                    <span>${escapeHtml(saveLabel)}</span>
                  </button>
                </div>
              </div>
            </td>
          </tr>
        `;
      }

      return `
        <tr data-row-index="${index}">
          <td class="code-cell"><span dir="ltr" class="grade-ltr">${escapeHtml(course.code)}</span></td>
          <td>${escapeHtml(course.name)}</td>
          <td><span dir="ltr" class="grade-ltr">${escapeHtml(course.grade)}</span></td>
          <td>${course.credits}</td>
          <td>
            <div class="review-actions">
              <span class="pill ${badge.cls}">${escapeHtml(badge.label)}</span>
              <button type="button" class="edit-row-btn" data-edit-index="${index}">
                ${escapeHtml(editLabel)}
              </button>
            </div>
          </td>
        </tr>
      `;
    })
    .join('');

  // Wire Save / اعتماد buttons
  parsedCoursesBody.querySelectorAll('[data-save-index]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const idx = Number(btn.dataset.saveIndex);
      const item = parsedCourses[idx];
      if (!item) return;

      const codeInput = parsedCoursesBody.querySelector(`[data-edit-code="${idx}"]`);
      const gradeSelect = parsedCoursesBody.querySelector(`[data-edit-grade="${idx}"]`);
      const creditsSelect = parsedCoursesBody.querySelector(`[data-edit-credits="${idx}"]`);

      const newCode = (codeInput?.value || '').trim();
      const newGrade = (gradeSelect?.value || '').trim();
      const newCredits = Number(creditsSelect?.value);

      if (!newCode) {
        showToast(isAr ? 'يرجى إدخال رمز المادة.' : 'Please enter a valid course code.');
        codeInput?.focus();
        return;
      }

      if (!newGrade) {
        showToast(isAr ? 'يرجى اختيار علامة أكاديمية صالحة قبل الاعتماد.' : 'Please select a valid academic grade before saving.');
        gradeSelect?.focus();
        return;
      }

      item.code = newCode;
      item.grade = newGrade;
      if (!Number.isNaN(newCredits) && newCredits >= 0 && newCredits <= 12) {
        item.credits = newCredits;
      }
      item.courseStatus = deriveStatusFromGrade(newGrade);
      item.status = 'Verified';
      item.isEditing = false;
      item.acknowledged = true;

      if (currentPlan?.questions) {
        currentPlan.questions
          .filter((q) => q.courseRowId === item.id)
          .forEach((q) => {
            if (!resolvedQuestionIds.includes(q.questionId)) {
              resolvedQuestionIds.push(q.questionId);
            }
          });
      }

      updateSummaryCards(true);
      renderParsedCourses();
      showToast(isAr ? `تم اعتماد المادة ${item.code} (${item.grade})` : `Saved ${item.code} (${item.grade}, ${item.credits} cr)`);
    });
  });

  // Wire Edit / تعديل buttons on verified rows
  parsedCoursesBody.querySelectorAll('[data-edit-index]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const idx = Number(btn.dataset.editIndex);
      const item = parsedCourses[idx];
      if (!item) return;
      item.isEditing = true;
      renderParsedCourses();
    });
  });
}

// ---- Confirm Plan Gate (API_CONTRACT: PUT /api/plans/{planId}/confirm) ----
confirmContinueBtn.addEventListener('click', async (event) => {
  const planId = currentPlan?.planId || ApiClient.getActivePlanId();
  if (!planId) return;

  const isAr = isArabicUi();
  const unresolved = parsedCourses.some(
    (c) => c.status === 'Needs Review' || c.courseStatus === 'unreadable' || c.isEditing
  );
  if (unresolved) {
    event.preventDefault();
    showToast(
      isAr
        ? 'يرجى تعديل واعتماد جميع المواد التي تحتاج مراجعة قبل المتابعة.'
        : 'Please save and resolve all "Needs Review" rows before confirming.'
    );
    return;
  }

  event.preventDefault();
  try {
    const res = await ApiClient.request(`/plans/${planId}/confirm`, {
      method: 'PUT',
      body: JSON.stringify({
        confirmedGpa: null,
        confirmedCompletedHours: null,
        courses: parsedCourses.map((c) => ({
          id: c.id,
          courseCode: c.code,
          matchedCatalogCode: c.code,
          grade: c.grade === '—' ? null : c.grade,
          credits: Number(c.credits),
          status: c.courseStatus,
          acknowledged: Boolean(c.acknowledged),
        })),
        resolvedQuestionIds,
      }),
    });
    if (res?.calculatedGpa != null) {
      calculatedGpaEl.textContent = Number(res.calculatedGpa).toFixed(2);
    }
    window.location.href = 'student-eligible.html';
  } catch (err) {
    showToast(err.message || 'Could not confirm study plan.');
  }
});

// ---- Load existing plan if present (DB plan -> HU sessionStorage -> HU API -> Manual Upload Fallback) ----
async function loadExistingPlan() {
  const huSession = localStorage.getItem('huSessionToken');
  if (huSession && huAutoSyncBar) {
    huAutoSyncBar.classList.remove('hidden');
  }

  const planId = ApiClient.getActivePlanId();
  if (planId && ApiClient.getToken()) {
    try {
      const plan = await ApiClient.request(`/plans/${planId}`, { method: 'GET' });
      if (plan && Array.isArray(plan.courses) && plan.courses.length > 0) {
        uploadedBadge.classList.remove('hidden');
        fileBarStatus.textContent = 'File processed successfully';
        populatePlanData(plan);
        if (huSession) {
          openOfficialHuPlanPreview(false);
        }
        return;
      }
    } catch {
      // Fall through to HU cached / session plan
    }
  }

  const cachedHuPlanRaw = sessionStorage.getItem('huInitialPlan');
  if (cachedHuPlanRaw) {
    try {
      const cachedHuPlan = JSON.parse(cachedHuPlanRaw);
      if (cachedHuPlan && Array.isArray(cachedHuPlan.courses) && cachedHuPlan.courses.length > 0) {
        uploadedFileName.textContent = 'HU Online Study Plan';
        uploadedFileSize.textContent = 'Synced via HU Academic Progress API';
        uploadedBadge.classList.remove('hidden');
        fileBarStatus.textContent = 'Fetched & parsed online successfully';
        populatePlanData(cachedHuPlan);
        if (huSession) {
          openOfficialHuPlanPreview(false);
        }
        return;
      }
    } catch {
      sessionStorage.removeItem('huInitialPlan');
    }
  }

  if (huSession) {
    try {
      const res = await ApiClient.request('/hu/my-plan', {
        method: 'GET',
        headers: { 'X-Hu-Session': huSession },
      });
      const loaded = await handleOnlineHuPlanResult(res, 'HU Online Study Plan');
      if (loaded) {
        openOfficialHuPlanPreview(false);
        return;
      }
    } catch (err) {
      const isAr = isArabicUi();
      const msg = isAr
        ? (err?.payload?.messageAr || err.message)
        : (err?.payload?.message || err.message);
      showManualUploadFallback(msg);
      return;
    }
  }

  if (sessionStorage.getItem('huOfferManualUpload') === '1') {
    showManualUploadFallback();
  }
}

document.addEventListener('app:languageChanged', () => renderParsedCourses());

renderParsedCourses();
loadExistingPlan();
