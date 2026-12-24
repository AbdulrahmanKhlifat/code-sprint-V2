const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const filterTabs = document.querySelectorAll('.filter-tab');
const allowedSection = document.getElementById('allowedSection');
const blockedSection = document.getElementById('blockedSection');
const allowedCoursesBody = document.getElementById('allowedCoursesBody');
const blockedCoursesBody = document.getElementById('blockedCoursesBody');

const allowedCourses = [];
const blockedCourses = [];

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

// ---- Helpers ----
function renderStars(score) {
  return '★'.repeat(score) + '☆'.repeat(5 - score);
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function renderTables() {
  if (allowedCourses.length === 0) {
    allowedCoursesBody.innerHTML = `
      <tr>
        <td colspan="6" style="text-align:center; padding:26px; color:var(--text-muted);">
          No eligible courses loaded yet.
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
            <td>${escapeHtml(c.credits)}</td>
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
    blockedCoursesBody.innerHTML = `
      <tr>
        <td colspan="6" style="text-align:center; padding:26px; color:var(--text-muted);">
          No restricted courses loaded yet.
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
            <td>${escapeHtml(c.credits)}</td>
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

// Default view: show both cards (matching mockup), with "All" or "Allowed This Term" ready to filter
renderTables();
