const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const planDropzone = document.getElementById('planDropzone');
const planFileInput = document.getElementById('planFileInput');
const planFileName = document.getElementById('planFileName');
const planFileSize = document.getElementById('planFileSize');
const planStatusBadge = document.getElementById('planStatusBadge');
const planStatusText = document.getElementById('planStatusText');
const changeFileBtn = document.getElementById('changeFileBtn');
const browseFileBtn = document.getElementById('browseFileBtn');
const promptTextarea = document.getElementById('promptTextarea');
const presetChips = document.querySelectorAll('.preset-chip');
const generateScheduleBtn = document.getElementById('generateScheduleBtn');
const acceptScheduleBtn = document.getElementById('acceptScheduleBtn');
const regenerateBtn = document.getElementById('regenerateBtn');
const suggestedScheduleBody = document.getElementById('suggestedScheduleBody');
const weeklyLoadSummary = document.getElementById('weeklyLoadSummary');
const exportCalendarBtn = document.getElementById('exportCalendarBtn');
const saveProfileBtn = document.getElementById('saveProfileBtn');
const understoodPanel = document.getElementById('understoodPanel');
const understoodSummary = document.getElementById('understoodSummary');
const citationsSummary = document.getElementById('citationsSummary');
const guideQuestionInput = document.getElementById('guideQuestionInput');
const askGuideBtn = document.getElementById('askGuideBtn');
const guideAnswerBox = document.getElementById('guideAnswerBox');
const toastEl = document.getElementById('toast');

let generatedSchedules = [];
let activeScheduleIndex = 0;
let currentCourses = [];
let isAccepted = false;
let lastCatalogSource = 'admin_catalog';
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
  toastTimer = setTimeout(() => toastEl.classList.add('hidden'), 3500);
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function renderSchedule() {
  if (currentCourses.length === 0) {
    const emptyMsg = window.I18n
      ? window.I18n.t('st_empty_schedule')
      : 'No schedule generated yet. Upload your student plan and enter a prompt to generate a schedule.';
    suggestedScheduleBody.innerHTML = `
      <tr>
        <td colspan="6" style="text-align:center; padding:28px; color:var(--text-muted);">
          ${escapeHtml(emptyMsg)}
        </td>
      </tr>
    `;
    acceptScheduleBtn.classList.remove('accepted');
    acceptScheduleBtn.querySelector('span').textContent = window.I18n
      ? window.I18n.t('st_accept_btn')
      : 'Accept Schedule';
    return;
  }

  suggestedScheduleBody.innerHTML = currentCourses
    .map(
      (course) => `
        <tr>
          <td>
            <div class="course-name">${escapeHtml(course.name)}</div>
            <div class="course-code">${escapeHtml(course.code)}</div>
          </td>
          <td>${escapeHtml(course.day)}</td>
          <td>${escapeHtml(course.timeSlot)}</td>
          <td>${escapeHtml(course.location)}</td>
          <td><span class="pill-type">${escapeHtml(course.type)}</span></td>
          <td>
            <span class="pill-status ${course.status === 'Accepted' ? 'accepted' : ''}">
              ${escapeHtml(course.status)}
            </span>
          </td>
        </tr>
      `
    )
    .join('');

  acceptScheduleBtn.classList.toggle('accepted', isAccepted);
  acceptScheduleBtn.querySelector('span').textContent = isAccepted
    ? 'Schedule Accepted'
    : 'Accept Schedule';
}

function mapScheduleOption(schedule) {
  return (schedule.sections || []).map((sec) => ({
    name: sec.courseName || sec.courseCode,
    code: sec.courseCode,
    day: sec.isTimeless ? 'Async / Timeless' : (sec.days || []).join(' & '),
    timeSlot: sec.isTimeless ? 'Flexible' : `${sec.startTime || ''} – ${sec.endTime || ''}`,
    location: sec.room || 'TBA',
    type: sec.isConditional ? 'Conditional' : 'Subject',
    status: isAccepted ? 'Accepted' : 'Suggested',
    credits: sec.credits || 0,
  }));
}

function selectScheduleOption(index) {
  const schedule = generatedSchedules[index];
  if (!schedule) return;
  activeScheduleIndex = index;
  isAccepted = false;
  currentCourses = mapScheduleOption(schedule);
  const huNote = lastCatalogSource === 'hu_available_courses' ? ' · Synced with HU availablecoursesinplan' : '';
  weeklyLoadSummary.textContent = `Weekly load: ${schedule.totalCredits || 0} Credits · ${currentCourses.length} Courses · Option ${index + 1} of ${generatedSchedules.length}${huNote}`;
  renderSchedule();
}

// ---- File Upload (API_CONTRACT: POST /api/plans/upload) ----
function formatFileSize(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${Math.round(kb)} KB`;
  return `${(kb / 1024).toFixed(1)} MB`;
}

async function handlePlanFile(file) {
  if (!file) return;
  const allowed = ['.pdf', '.png', '.jpg', '.jpeg'];
  const lower = file.name.toLowerCase();
  if (!allowed.some((ext) => lower.endsWith(ext))) {
    showToast('Please upload a PDF or image (PNG/JPG) study plan.');
    return;
  }

  planFileName.textContent = file.name;
  planFileSize.textContent = formatFileSize(file.size);
  planStatusBadge.classList.remove('hidden');
  planStatusText.textContent = 'Uploading...';

  try {
    const formData = new FormData();
    formData.append('file', file);
    const plan = await ApiClient.request('/plans/upload', {
      method: 'POST',
      body: formData,
    });
    if (plan?.planId) ApiClient.setActivePlanId(plan.planId);
    planStatusText.textContent = 'Uploaded successfully';
    showToast(`Uploaded ${file.name}. Confirm courses in Step 2 before generating.`);
  } catch (err) {
    planStatusText.textContent = 'Upload failed';
    showToast(err.message || 'Could not upload plan.');
  }
}

changeFileBtn.addEventListener('click', () => planFileInput.click());
browseFileBtn.addEventListener('click', () => planFileInput.click());

planFileInput.addEventListener('change', (e) => {
  handlePlanFile(e.target.files?.[0]);
  planFileInput.value = '';
});

planDropzone.addEventListener('dragover', (e) => {
  e.preventDefault();
  planDropzone.classList.add('drag-over');
});

planDropzone.addEventListener('dragleave', () => {
  planDropzone.classList.remove('drag-over');
});

planDropzone.addEventListener('drop', (e) => {
  e.preventDefault();
  planDropzone.classList.remove('drag-over');
  handlePlanFile(e.dataTransfer?.files?.[0]);
});

// ---- Prompt Presets ----
presetChips.forEach((chip) => {
  chip.addEventListener('click', () => {
    promptTextarea.value = chip.dataset.preset || '';
    promptTextarea.focus();
  });
});

// ---- Generate / Cycle Schedule (API_CONTRACT: POST /api/plans/{planId}/schedules/generate) ----
async function generateSchedule(cycleExisting = false) {
  if (cycleExisting && generatedSchedules.length > 1) {
    const nextIdx = (activeScheduleIndex + 1) % generatedSchedules.length;
    selectScheduleOption(nextIdx);
    showToast(`Showing schedule option ${nextIdx + 1} of ${generatedSchedules.length}`);
    return;
  }

  const prompt = promptTextarea.value.trim();
  if (!prompt) {
    showToast('Please enter a prompt describing your preferred schedule.');
    return;
  }

  const planId = ApiClient.getActivePlanId();
  if (!planId) {
    showToast('Please upload and confirm your study plan first.');
    return;
  }

  const isArabic = /[\u0600-\u06FF]/.test(prompt);
  generateScheduleBtn.disabled = true;
  generateScheduleBtn.querySelector('span').textContent = 'Generating...';

  try {
    const data = await ApiClient.request(`/plans/${planId}/schedules/generate`, {
      method: 'POST',
      body: JSON.stringify({
        prompt,
        language: isArabic ? 'ar' : 'en',
        advisorApproval: false,
        acceptPartialHours: false,
      }),
    });
    lastCatalogSource = data.catalogSource || 'admin_catalog';

    if (understoodPanel) {
      const conds = (data.understood?.conditions || []).map((c) => escapeHtml(c.label || c.value));
      const prefs = (data.understood?.preferences || []).map((p) => escapeHtml(p.label || p.value));
      const cites = (data.citations || data.schedules?.[0]?.citations || []);

      understoodPanel.classList.remove('hidden');
      if (data.refused) {
        understoodSummary.innerHTML = `<strong style="color:#dc2626;">Refused (${escapeHtml(data.refusalCode || 'RULE_VIOLATION')}):</strong> ${escapeHtml(data.refusalReason || '')}`;
      } else {
        const conflictNote = data.conflictExplanation ? `<div style="color:#d97706; margin-top:4px;">${escapeHtml(data.conflictExplanation)}</div>` : '';
        const partialNote = data.partialHoursProposal ? `<div style="color:#d97706; margin-top:4px;">${escapeHtml(data.partialHoursProposal.reason || '')}</div>` : '';
        understoodSummary.innerHTML =
          `<strong>What I Understood:</strong> ` +
          `<span><strong>Conditions (Hard):</strong> ${conds.length ? conds.join(' · ') : 'Standard rules (R1–R9)'}</span> | ` +
          `<span><strong>Preferences (Soft):</strong> ${prefs.length ? prefs.join(' · ') : 'None'}</span>` +
          conflictNote + partialNote;
      }

      citationsSummary.innerHTML = cites.length
        ? cites
            .map(
              (c) =>
                `<div><strong>Article ${c.articleNumber} (p.${c.pageNumber}):</strong> &ldquo;${escapeHtml(c.verbatimQuote)}&rdquo;</div>`
            )
            .join('')
        : '';
    }

    if (data.refused) {
      generatedSchedules = [];
      currentCourses = [];
      document.addEventListener('app:languageChanged', () => renderSchedule());

renderSchedule();
      weeklyLoadSummary.textContent = data.refusalReason || 'Request refused by registration rules.';
      showToast(data.refusalReason || 'Request refused by registration rules.');
      return;
    }

    generatedSchedules = data.schedules || [];
    if (generatedSchedules.length === 0) {
      currentCourses = [];
      document.addEventListener('app:languageChanged', () => renderSchedule());

renderSchedule();
      showToast('No rule-compliant schedules matched your request.');
      return;
    }

    selectScheduleOption(0);
    if (data.partialHoursProposal?.requiresConsent) {
      showToast(data.partialHoursProposal.reason || 'Partial hours schedule generated.');
    } else {
      showToast(`Generated ${generatedSchedules.length} rule-compliant schedule option(s)!`);
    }
  } catch (err) {
    showToast(err.message || 'Could not generate schedule. Ensure you are logged in and your plan is confirmed.');
  } finally {
    generateScheduleBtn.disabled = false;
    generateScheduleBtn.querySelector('span').textContent = 'Generate Schedule';
  }
}

generateScheduleBtn.addEventListener('click', () => generateSchedule(false));
regenerateBtn.addEventListener('click', () => generateSchedule(true));

// ---- Accept Schedule ----
acceptScheduleBtn.addEventListener('click', () => {
  if (currentCourses.length === 0) return;
  isAccepted = true;
  currentCourses = currentCourses.map((c) => ({ ...c, status: 'Accepted' }));
  document.addEventListener('app:languageChanged', () => renderSchedule());

renderSchedule();
  showToast('Schedule accepted! You can now export or save it to your profile.');
});

// ---- Export to Calendar (.ics) ----
exportCalendarBtn.addEventListener('click', () => {
  if (currentCourses.length === 0) {
    showToast('Generate a schedule before exporting.');
    return;
  }

  const lines = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//AI Timetable Assistant//Student Schedule//EN',
  ];

  currentCourses.forEach((course, idx) => {
    lines.push('BEGIN:VEVENT');
    lines.push(`UID:course-${idx + 1}@timetable.local`);
    lines.push(`SUMMARY:${course.name} (${course.code})`);
    lines.push(`LOCATION:${course.location}`);
    lines.push(`DESCRIPTION:${course.day} ${course.timeSlot}`);
    lines.push('END:VEVENT');
  });

  lines.push('END:VCALENDAR');

  const blob = new Blob([lines.join('\r\n')], { type: 'text/calendar;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = 'student_schedule.ics';
  a.click();
  URL.revokeObjectURL(url);
  showToast('Exported student_schedule.ics');
});

// ---- Save to Profile ----
saveProfileBtn.addEventListener('click', () => {
  if (currentCourses.length === 0) {
    showToast('Generate a schedule before saving.');
    return;
  }
  localStorage.setItem('savedStudentSchedule', JSON.stringify(currentCourses));
  showToast('Schedule saved to your student profile!');
});

// ---- Registration Guide Q&A (API_CONTRACT: POST /api/guide/ask) ----
if (askGuideBtn && guideQuestionInput && guideAnswerBox) {
  askGuideBtn.addEventListener('click', async () => {
    const question = guideQuestionInput.value.trim();
    if (!question) return;

    const isArabic = /[\u0600-\u06FF]/.test(question);
    askGuideBtn.disabled = true;
    try {
      const res = await ApiClient.request('/guide/ask', {
        method: 'POST',
        body: JSON.stringify({ question, language: isArabic ? 'ar' : 'en' }),
      });

      guideAnswerBox.classList.remove('hidden');
      const answerText = isArabic ? res.answerAr || res.answer : res.answer || res.answerAr;
      const citesHtml = (res.citations || [])
        .map(
          (c) =>
            `<div style="margin-top:6px; font-size:0.85rem; color:var(--text-muted);"><strong>Article ${c.articleNumber} (p.${c.pageNumber}):</strong> &ldquo;${escapeHtml(c.verbatimQuote)}&rdquo;</div>`
        )
        .join('');

      const badge = res.refused
        ? `<strong style="color:#d97706;">Refused (Out of Guide Scope):</strong> `
        : `<strong style="color:#16a34a;">Guide Answer:</strong> `;

      guideAnswerBox.innerHTML = `<div>${badge}${escapeHtml(answerText || '')}</div>${citesHtml}`;
    } catch (err) {
      showToast(err.message || 'Could not query the Registration Guide.');
    } finally {
      askGuideBtn.disabled = false;
    }
  });
}

document.addEventListener('app:languageChanged', () => renderSchedule());

renderSchedule();
