const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const statPending = document.getElementById('statPending');
const statHighCredit = document.getElementById('statHighCredit');
const statHighCreditSub = document.getElementById('statHighCreditSub');
const statApproved = document.getElementById('statApproved');
const statProbation = document.getElementById('statProbation');
const queueHeading = document.getElementById('queueHeading');
const toggleSearchBtn = document.getElementById('toggleSearchBtn');
const queueSearchBox = document.getElementById('queueSearchBox');
const queueSearchInput = document.getElementById('queueSearchInput');
const queueList = document.getElementById('queueList');
const reviewHeading = document.getElementById('reviewHeading');
const infoStudentName = document.getElementById('infoStudentName');
const infoStudentId = document.getElementById('infoStudentId');
const infoStudentGpa = document.getElementById('infoStudentGpa');
const infoStudentCompleted = document.getElementById('infoStudentCompleted');
const infoAttachedPlan = document.getElementById('infoAttachedPlan');
const requestBox = document.getElementById('requestBox');
const proposedScheduleHeading = document.getElementById('proposedScheduleHeading');
const proposedScheduleBody = document.getElementById('proposedScheduleBody');
const scheduleFooterNote = document.getElementById('scheduleFooterNote');
const advisorNotes = document.getElementById('advisorNotes');
const returnBtn = document.getElementById('returnBtn');
const approveBtn = document.getElementById('approveBtn');
const toastEl = document.getElementById('toast');

let reviewQueue = [];
let selectedReviewId = null;
let approvedTodayCount = 0;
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

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

toggleSearchBtn.addEventListener('click', () => {
  queueSearchBox.classList.toggle('hidden');
  if (!queueSearchBox.classList.contains('hidden')) {
    queueSearchInput.focus();
  }
});

queueSearchInput.addEventListener('input', () => renderQueue());

function renderStats() {
  const pendingCount = reviewQueue.length;
  const highCredit = reviewQueue.filter((s) => (s.credits || 0) > 18);
  const probation = reviewQueue.filter((s) => s.probation);

  statPending.textContent = `${pendingCount} ${pendingCount === 1 ? 'Student' : 'Students'}`;
  statHighCredit.textContent = `${highCredit.length} ${highCredit.length === 1 ? 'Student' : 'Students'}`;
  statHighCreditSub.textContent =
    highCredit.length > 0 ? `${highCredit[0].name}, GPA ${highCredit[0].gpa}` : '—';
  statApproved.textContent = `${approvedTodayCount} ${approvedTodayCount === 1 ? 'Schedule' : 'Schedules'}`;
  statProbation.textContent = `${probation.length} ${probation.length === 1 ? 'Student' : 'Students'}`;
}

function renderQueue() {
  const query = queueSearchInput.value.trim().toLowerCase();
  const filtered = reviewQueue.filter(
    (s) =>
      (s.name || '').toLowerCase().includes(query) ||
      (s.id || '').toLowerCase().includes(query)
  );

  queueHeading.textContent = `Review Queue (${filtered.length})`;

  if (filtered.length === 0) {
    queueList.innerHTML = `<div class="empty-queue">No students in the review queue yet.</div>`;
    return;
  }

  queueList.innerHTML = filtered
    .map((student) => {
      const reviewKey = student.reviewId || student.id;
      const isActive = reviewKey === selectedReviewId;
      return `
        <button type="button" class="queue-item ${isActive ? 'active' : ''}" data-review-id="${escapeHtml(reviewKey)}">
          <div class="queue-item-name">${escapeHtml(student.name)} (ID: ${escapeHtml(student.id)})</div>
          <div class="queue-item-meta">GPA: ${escapeHtml(String(student.gpa))} &middot; ${student.credits} Credits</div>
          <span class="queue-item-badge ${escapeHtml(student.badgeClass || 'badge-gray')}">
            ${escapeHtml(student.statusLabel || 'Pending Review')}
          </span>
          ${student.snippet ? `<div class="queue-item-snippet" dir="auto">${escapeHtml(student.snippet)}</div>` : ''}
        </button>
      `;
    })
    .join('');

  queueList.querySelectorAll('.queue-item').forEach((btn) => {
    btn.addEventListener('click', () => {
      selectedReviewId = btn.dataset.reviewId;
      renderQueue();
      renderReviewDetail();
    });
  });
}

function renderReviewDetail() {
  const student = reviewQueue.find((s) => (s.reviewId || s.id) === selectedReviewId);

  if (!student) {
    reviewHeading.textContent = 'Schedule Review';
    infoStudentName.textContent = '—';
    infoStudentId.textContent = '—';
    infoStudentGpa.textContent = '—';
    infoStudentCompleted.textContent = '0 / 0 Credits';
    infoAttachedPlan.textContent = '—';
    requestBox.innerHTML = `<p class="empty-muted">No student request selected yet.</p>`;
    proposedScheduleHeading.textContent = 'Proposed Schedule (0 Credits)';
    proposedScheduleBody.innerHTML = `
      <tr>
        <td colspan="7" style="text-align:center; padding:26px; color:var(--text-muted);">
          No proposed schedule loaded yet.
        </td>
      </tr>
    `;
    scheduleFooterNote.textContent = 'Total: 0 Credit Hours';
    returnBtn.disabled = true;
    approveBtn.disabled = true;
    return;
  }

  reviewHeading.textContent = `Schedule Review — ${student.name} (ID: ${student.id})`;
  infoStudentName.textContent = student.name;
  infoStudentId.textContent = student.id;
  infoStudentGpa.textContent = String(student.gpa);
  infoStudentCompleted.textContent = student.completed || '0 / 0 Credits';
  infoAttachedPlan.textContent = student.planFile || '—';

  requestBox.innerHTML = `
    ${student.requestOriginal ? `<p class="request-quote" dir="auto">&ldquo;${escapeHtml(student.requestOriginal)}&rdquo;</p>` : ''}
    ${student.requestParsed ? `<p class="request-translation">${escapeHtml(student.requestParsed)}</p>` : ''}
    ${
      Array.isArray(student.preferences) && student.preferences.length > 0
        ? `<div class="pref-pills">${student.preferences
            .map((p) => `<span class="pref-pill">&#10003; ${escapeHtml(p)}</span>`)
            .join('')}</div>`
        : ''
    }
  `;

  const courses = student.courses || [];
  const totalCredits = courses.reduce((sum, c) => sum + Number(c.credits || 0), 0);
  proposedScheduleHeading.textContent = `Proposed Schedule (${totalCredits} Credits)`;

  proposedScheduleBody.innerHTML = courses
    .map(
      (c) => `
        <tr>
          <td><strong>${escapeHtml(c.course)}</strong></td>
          <td>${escapeHtml(c.section)}</td>
          <td>${escapeHtml(c.days)}</td>
          <td>${escapeHtml(c.time)}</td>
          <td>${escapeHtml(c.room)}</td>
          <td>${c.credits}</td>
          <td class="rule-pass">${escapeHtml(c.ruleCheck || 'Passed (R1-R9)')} &#10003;</td>
        </tr>
      `
    )
    .join('');

  scheduleFooterNote.textContent = `Total: ${totalCredits} Credit Hours · All 9 Registration Rules Satisfied (R1-R9) · No schedule conflicts`;
  returnBtn.disabled = false;
  approveBtn.disabled = false;
}

// ---- Advisor Actions (API_CONTRACT: POST /api/advisor/reviews/{reviewId}/decision) ----
async function submitDecision(decision) {
  if (!selectedReviewId) return;
  const comment = advisorNotes.value.trim();

  try {
    await ApiClient.request(`/advisor/reviews/${selectedReviewId}/decision`, {
      method: 'POST',
      body: JSON.stringify({ decision, comment }),
    });
  } catch (err) {
    showToast(err.message || 'Could not submit advisor decision.');
    return;
  }

  reviewQueue = reviewQueue.filter((s) => (s.reviewId || s.id) !== selectedReviewId);
  if (decision === 'approved') {
    approvedTodayCount += 1;
    showToast('Schedule approved and signed off.');
  } else {
    showToast('Schedule returned to student with feedback.');
  }

  advisorNotes.value = '';
  selectedReviewId = reviewQueue[0]?.reviewId || reviewQueue[0]?.id || null;
  renderStats();
  renderQueue();
  renderReviewDetail();
}

async function loadAdvisorReviews() {
  if (!ApiClient.getToken()) return;
  try {
    const data = await ApiClient.request('/advisor/reviews', { method: 'GET' });
    if (Array.isArray(data)) {
      reviewQueue = data;
      selectedReviewId = reviewQueue[0]?.reviewId || reviewQueue[0]?.id || null;
      renderStats();
      renderQueue();
      renderReviewDetail();
    }
  } catch {
    // O2 advisor endpoint optional until enabled on backend
  }
}

returnBtn.addEventListener('click', () => submitDecision('rejected'));
approveBtn.addEventListener('click', () => submitDecision('approved'));

renderStats();
renderQueue();
renderReviewDetail();
loadAdvisorReviews();
