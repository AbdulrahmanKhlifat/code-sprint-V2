const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const filterTabs = document.querySelectorAll('.filter-tab');
const allowedSection = document.getElementById('allowedSection');
const blockedSection = document.getElementById('blockedSection');
const allowedCoursesBody = document.getElementById('allowedCoursesBody');
const blockedCoursesBody = document.getElementById('blockedCoursesBody');
const allowedCountBadge = document.getElementById('allowedCountBadge');
const blockedCountBadge = document.getElementById('blockedCountBadge');
const eligibleFooterText = document.getElementById('eligibleFooterText');
const kpiAllowedCount = document.getElementById('kpiAllowedCount');
const kpiBlockedCount = document.getElementById('kpiBlockedCount');
const kpiAvailableCredits = document.getElementById('kpiAvailableCredits');

let allowedCourses = [];
let blockedCourses = [];
let catalogSource = 'admin_catalog';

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

function renderStars(score) {
  const s = Math.max(1, Math.min(5, Number(score) || 3));
  return '★'.repeat(s) + '☆'.repeat(5 - s);
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function updateCounts() {
  const total = allowedCourses.length + blockedCourses.length;
  const totalCredits = allowedCourses.reduce((sum, c) => sum + Number(c.credits || 0), 0);
  const isAr = window.I18n && window.I18n.getLang() === 'ar';

  if (kpiAllowedCount) kpiAllowedCount.textContent = String(allowedCourses.length);
  if (kpiBlockedCount) kpiBlockedCount.textContent = String(blockedCourses.length);
  if (kpiAvailableCredits) kpiAvailableCredits.textContent = String(totalCredits);

  filterTabs.forEach((tab) => {
    const type = tab.dataset.filter;
    if (type === 'all') tab.textContent = `${isAr ? 'الكل' : 'All'} (${total})`;
    if (type === 'allowed') tab.textContent = `${isAr ? 'المتاحة هذا الفصل' : 'Allowed This Term'} (${allowedCourses.length})`;
    if (type === 'blocked') tab.textContent = `${isAr ? 'غير المتاحة' : 'Not Allowed'} (${blockedCourses.length})`;
  });

  if (allowedCountBadge) {
    allowedCountBadge.textContent = isAr
      ? `${allowedCourses.length} مادة متاحة`
      : `${allowedCourses.length} Courses Available`;
  }
  if (blockedCountBadge) {
    blockedCountBadge.textContent = isAr
      ? `${blockedCourses.length} مادة ممنوعة`
      : `${blockedCourses.length} Restricted`;
  }
  if (eligibleFooterText) {
    const huSuffix =
      catalogSource === 'hu_available_courses'
        ? (isAr ? ' · متزامن مع بوابة الجامعة (availablecoursesinplan)' : ' · Synced live with HU availablecoursesinplan')
        : '';
    eligibleFooterText.textContent = isAr
      ? `جاهز لبناء الجدول · ${totalCredits} ساعة متاحة${huSuffix}`
      : `Ready to schedule · ${totalCredits} total credits available${huSuffix}`;
  }
}

function renderTables() {
  updateCounts();

  if (allowedCourses.length === 0) {
    const emptyAllowed = window.I18n ? window.I18n.t('se_empty_allowed') : 'No eligible courses loaded yet.';
    allowedCoursesBody.innerHTML = `
      <tr>
        <td colspan="6" style="text-align:center; padding:26px; color:var(--text-muted);">
          ${escapeHtml(emptyAllowed)}
        </td>
      </tr>
    `;
  } else {
    allowedCoursesBody.innerHTML = allowedCourses
      .map(
        (c) => `
          <tr>
            <td class="code-cell">${escapeHtml(c.code)}</td>
            <td>${escapeHtml(c.name)}</td>
            <td>${escapeHtml(String(c.credits))}</td>
            <td>
              <span class="difficulty-pill">
                <span class="stars">${renderStars(c.difficulty)}</span>
                <span>${c.difficulty}/5</span>
              </span>
            </td>
            <td>${escapeHtml(c.reason)}</td>
            <td><span class="pill pill-blue">${escapeHtml(c.source)}</span></td>
          </tr>
        `
      )
      .join('');
  }

  if (blockedCourses.length === 0) {
    const emptyBlocked = window.I18n ? window.I18n.t('se_empty_blocked') : 'No restricted courses loaded yet.';
    blockedCoursesBody.innerHTML = `
      <tr>
        <td colspan="6" style="text-align:center; padding:26px; color:var(--text-muted);">
          ${escapeHtml(emptyBlocked)}
        </td>
      </tr>
    `;
  } else {
    blockedCoursesBody.innerHTML = blockedCourses
      .map(
        (c) => `
          <tr>
            <td class="code-cell">${escapeHtml(c.code)}</td>
            <td>${escapeHtml(c.name)}</td>
            <td>${escapeHtml(String(c.credits))}</td>
            <td><span class="pill ${c.badgeType}">${escapeHtml(c.restriction)}</span></td>
            <td>${escapeHtml(c.reason)}</td>
            <td><span class="pill pill-gray">${escapeHtml(c.source)}</span></td>
          </tr>
        `
      )
      .join('');
  }
}

// ---- Filter Tabs ----
filterTabs.forEach((tab) => {
  tab.addEventListener('click', () => {
    filterTabs.forEach((t) => t.classList.remove('active'));
    tab.classList.add('active');

    const filter = tab.dataset.filter;
    if (filter === 'all') {
      allowedSection.classList.remove('hidden');
      blockedSection.classList.remove('hidden');
    } else if (filter === 'allowed') {
      allowedSection.classList.remove('hidden');
      blockedSection.classList.add('hidden');
    } else if (filter === 'blocked') {
      allowedSection.classList.add('hidden');
      blockedSection.classList.remove('hidden');
    }
  });
});

// ---- Load Eligibility (API_CONTRACT: GET /api/plans/{planId}/eligibility) ----
async function loadEligibility() {
  const planId = ApiClient.getActivePlanId();
  if (!planId || !ApiClient.getToken()) return;

  try {
    const data = await ApiClient.request(`/plans/${planId}/eligibility`, { method: 'GET' });
    catalogSource = data.catalogSource || 'admin_catalog';
    const combinedAllowed = [...(data.allowed || []), ...(data.conditional || [])];

    allowedCourses = combinedAllowed.map((c) => {
      const citation = c.citations && c.citations[0];
      return {
        code: c.courseCode,
        name: c.courseName,
        credits: Number(c.credits || 0).toFixed(1),
        difficulty: c.difficulty || 3,
        reason: c.reason || '',
        source: citation ? `Article ${citation.articleNumber}` : 'Guide',
      };
    });

    blockedCourses = (data.blocked || []).map((c) => {
      const citation = c.citations && c.citations[0];
      const ruleCode = (c.violatedRules && c.violatedRules[0]) || 'Rule';
      return {
        code: c.courseCode,
        name: c.courseName,
        credits: Number(c.credits || 0).toFixed(1),
        restriction: `${ruleCode}`,
        badgeType: ruleCode === 'R5' || ruleCode === 'R6' ? 'pill-amber' : 'pill-red',
        reason: c.reason || '',
        source: citation ? `Article ${citation.articleNumber}` : 'Guide',
      };
    });

    renderTables();
  } catch {
    // Keep empty state if plan is not confirmed or user is not logged in
  }
}

document.addEventListener('app:languageChanged', () => renderTables());

renderTables();
loadEligibility();
