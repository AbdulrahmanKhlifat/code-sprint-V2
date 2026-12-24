const API_BASE_URL = 'http://localhost:5129/api';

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
const toastEl = document.getElementById('toast');

// ---- Schedule Variants (Default matches mockup) ----
const SCHEDULE_VARIANTS = [
  {
    summary: 'Weekly load: 15 Credits · 5 Courses · Friday afternoon free',
    courses: [
      { name: 'Introduction to Computer Science', code: 'CS-101', day: 'Mon & Wed', timeSlot: '09:00 AM – 10:30 AM', location: 'Lecture Hall 301', type: 'Subject', status: 'Suggested' },
      { name: 'Calculus & Analytical Geometry', code: 'MATH-120', day: 'Mon & Wed', timeSlot: '11:00 AM – 12:30 PM', location: 'Room 204', type: 'Subject', status: 'Suggested' },
      { name: 'Physics I: Mechanics & Lab', code: 'PHYS-110', day: 'Tue & Thu', timeSlot: '09:00 AM – 10:30 AM', location: 'Science Lab B', type: 'Subject', status: 'Suggested' },
      { name: 'Discrete Mathematics', code: 'MATH-216', day: 'Tue & Thu', timeSlot: '11:00 AM – 12:30 PM', location: 'Hall A', type: 'Subject', status: 'Suggested' },
      { name: 'Software Engineering Fundamentals', code: 'SE-202', day: 'Fri', timeSlot: '09:00 AM – 11:30 AM', location: 'Tech Lab 4', type: 'Subject', status: 'Suggested' },
    ],
  },
  {
    summary: 'Weekly load: 15 Credits · 5 Courses · No Friday classes',
    courses: [
      { name: 'Introduction to Computer Science', code: 'CS-101', day: 'Mon & Wed', timeSlot: '08:30 AM – 10:00 AM', location: 'Lecture Hall 301', type: 'Subject', status: 'Suggested' },
      { name: 'Calculus & Analytical Geometry', code: 'MATH-120', day: 'Mon & Wed', timeSlot: '10:30 AM – 12:00 PM', location: 'Room 204', type: 'Subject', status: 'Suggested' },
      { name: 'Software Engineering Fundamentals', code: 'SE-202', day: 'Mon & Wed', timeSlot: '01:00 PM – 02:30 PM', location: 'Tech Lab 4', type: 'Subject', status: 'Suggested' },
      { name: 'Physics I: Mechanics & Lab', code: 'PHYS-110', day: 'Tue & Thu', timeSlot: '09:00 AM – 10:30 AM', location: 'Science Lab B', type: 'Subject', status: 'Suggested' },
      { name: 'Discrete Mathematics', code: 'MATH-216', day: 'Tue & Thu', timeSlot: '11:00 AM – 12:30 PM', location: 'Hall A', type: 'Subject', status: 'Suggested' },
    ],
  },
  {
    summary: 'Weekly load: 15 Credits · 5 Courses · Morning classes only',
    courses: [
      { name: 'Introduction to Computer Science', code: 'CS-101', day: 'Mon & Wed', timeSlot: '08:30 AM – 10:00 AM', location: 'Lecture Hall 301', type: 'Subject', status: 'Suggested' },
      { name: 'Discrete Mathematics', code: 'MATH-216', day: 'Mon & Wed', timeSlot: '10:15 AM – 11:45 AM', location: 'Hall A', type: 'Subject', status: 'Suggested' },
      { name: 'Physics I: Mechanics & Lab', code: 'PHYS-110', day: 'Tue & Thu', timeSlot: '08:30 AM – 10:00 AM', location: 'Science Lab B', type: 'Subject', status: 'Suggested' },
      { name: 'Calculus & Analytical Geometry', code: 'MATH-120', day: 'Tue & Thu', timeSlot: '10:15 AM – 11:45 AM', location: 'Room 204', type: 'Subject', status: 'Suggested' },
      { name: 'Software Engineering Fundamentals', code: 'SE-202', day: 'Fri', timeSlot: '09:00 AM – 11:30 AM', location: 'Tech Lab 4', type: 'Subject', status: 'Suggested' },
    ],
  },
];

let currentVariantIndex = 0;
let currentCourses = [];
let isAccepted = false;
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

// ---- Toast ----
function showToast(message) {
  toastEl.textContent = message;
  toastEl.classList.remove('hidden');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    toastEl.classList.add('hidden');
  }, 3200);
}

// ---- Render Schedule Table ----
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function renderSchedule() {
  if (currentCourses.length === 0) {
    suggestedScheduleBody.innerHTML = `
      <tr>
        <td colspan="6" style="text-align:center; padding:28px; color:var(--text-muted);">
          No schedule generated yet. Upload your student plan and enter a prompt to generate a schedule.
        </td>
      </tr>
    `;
    acceptScheduleBtn.classList.remove('accepted');
    acceptScheduleBtn.querySelector('span').textContent = 'Accept Schedule';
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

// ---- File Upload ----
function formatFileSize(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${Math.round(kb)} KB`;
  return `${(kb / 1024).toFixed(1)} MB`;
}

function handlePlanFile(file) {
  if (!file) return;
  const allowed = ['.pdf', '.csv', '.doc', '.docx'];
  const lower = file.name.toLowerCase();
  if (!allowed.some((ext) => lower.endsWith(ext))) {
    showToast('Please upload a PDF, CSV, or DOCX file.');
    return;
  }

  planFileName.textContent = file.name;
  planFileSize.textContent = formatFileSize(file.size);
  planStatusBadge.classList.remove('hidden');
  planStatusText.textContent = 'Uploaded successfully';
  showToast(`Uploaded ${file.name}`);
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

// ---- Generate / Regenerate Schedule ----
async function generateSchedule(cycleNext = false) {
  const prompt = promptTextarea.value.trim();
  if (!prompt) {
    showToast('Please enter a prompt describing your preferred schedule.');
    return;
  }

  generateScheduleBtn.disabled = true;
  generateScheduleBtn.querySelector('span').textContent = 'Generating...';

  try {
    const response = await fetch(`${API_BASE_URL}/schedule/generate`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ prompt, planFile: planFileName.textContent }),
    });

    if (response.ok) {
      const data = await response.json();
      if (Array.isArray(data.courses) && data.courses.length > 0) {
        currentCourses = data.courses;
        if (data.summary) weeklyLoadSummary.textContent = data.summary;
        isAccepted = false;
        renderSchedule();
        showToast('AI schedule generated!');
        return;
      }
    }
  } catch {
    // Fallback to smart local preview variants until backend AI endpoint is live
  } finally {
    generateScheduleBtn.disabled = false;
    generateScheduleBtn.querySelector('span').textContent = 'Generate Schedule';
  }

  if (cycleNext) {
    currentVariantIndex = (currentVariantIndex + 1) % SCHEDULE_VARIANTS.length;
  } else {
    const lowerPrompt = prompt.toLowerCase();
    if (lowerPrompt.includes('no friday')) {
      currentVariantIndex = 1;
    } else if (lowerPrompt.includes('morning')) {
      currentVariantIndex = 2;
    } else {
      currentVariantIndex = 0;
    }
  }

  const chosen = SCHEDULE_VARIANTS[currentVariantIndex];
  currentCourses = chosen.courses.map((c) => ({ ...c, status: 'Suggested' }));
  weeklyLoadSummary.textContent = chosen.summary;
  isAccepted = false;
  renderSchedule();
  showToast('Suggested schedule updated!');
}

generateScheduleBtn.addEventListener('click', () => generateSchedule(false));
regenerateBtn.addEventListener('click', () => generateSchedule(true));

// ---- Accept Schedule ----
acceptScheduleBtn.addEventListener('click', () => {
  isAccepted = true;
  currentCourses = currentCourses.map((c) => ({ ...c, status: 'Accepted' }));
  renderSchedule();
  showToast('Schedule accepted! You can now export or save it to your profile.');
});

// ---- Export to Calendar (.ics) ----
exportCalendarBtn.addEventListener('click', () => {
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
  localStorage.setItem('savedStudentSchedule', JSON.stringify(currentCourses));
  showToast('Schedule saved to your student profile!');
});

// Initial render
renderSchedule();
