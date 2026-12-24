const PAGE_SIZE = 5;

const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const dropzone = document.getElementById('dropzone');
const csvFileInput = document.getElementById('csvFileInput');
const uploadCsvBtn = document.getElementById('uploadCsvBtn');
const browseLinkBtn = document.getElementById('browseLinkBtn');
const fileNameEl = document.getElementById('fileName');
const fileSizeEl = document.getElementById('fileSize');
const fileCheckBadge = document.getElementById('fileCheckBadge');
const importStatusBadge = document.getElementById('importStatusBadge');
const importStatusText = document.getElementById('importStatusText');
const categoryFilterChip = document.getElementById('categoryFilterChip');
const clearFilterBtn = document.getElementById('clearFilterBtn');
const restoreFilterBtn = document.getElementById('restoreFilterBtn');
const scheduleTableBody = document.getElementById('scheduleTableBody');
const entriesSummary = document.getElementById('entriesSummary');
const prevPageBtn = document.getElementById('prevPageBtn');
const nextPageBtn = document.getElementById('nextPageBtn');
const toastEl = document.getElementById('toast');

// ---- Schedule Data (starts empty until CSV upload or backend load) ----
let scheduleData = [];
let currentPage = 1;
let activeCategoryFilter = 'Schedule';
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

// ---- Table Rendering & Pagination ----
function getFilteredData() {
  if (!activeCategoryFilter) return scheduleData;
  return scheduleData.filter(
    (item) => item.category.toLowerCase() === activeCategoryFilter.toLowerCase()
  );
}

function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = text;
  return div.innerHTML;
}

function renderTable() {
  const filtered = getFilteredData();
  const total = filtered.length;
  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));

  if (currentPage > totalPages) currentPage = totalPages;

  const startIndex = (currentPage - 1) * PAGE_SIZE;
  const endIndex = Math.min(startIndex + PAGE_SIZE, total);
  const pageItems = filtered.slice(startIndex, endIndex);

  if (pageItems.length === 0) {
    scheduleTableBody.innerHTML = `
      <tr>
        <td colspan="5" style="text-align:center; padding:28px; color:var(--text-muted);">
          No schedule entries found. Upload a CSV file to populate this table.
        </td>
      </tr>
    `;
    entriesSummary.textContent = 'Showing 0 of 0 entries';
  } else {
    scheduleTableBody.innerHTML = pageItems
      .map(
        (row) => `
          <tr>
            <td>${escapeHtml(row.subject)}</td>
            <td>${escapeHtml(row.day)}</td>
            <td>${escapeHtml(row.time)}</td>
            <td>${escapeHtml(row.room)}</td>
            <td>${escapeHtml(row.category)}</td>
          </tr>
        `
      )
      .join('');
    entriesSummary.textContent = `Showing ${startIndex + 1}-${endIndex} of ${total} entries`;
  }

  prevPageBtn.disabled = currentPage <= 1;
  nextPageBtn.disabled = currentPage >= totalPages;
}

prevPageBtn.addEventListener('click', () => {
  if (currentPage > 1) {
    currentPage -= 1;
    renderTable();
  }
});

nextPageBtn.addEventListener('click', () => {
  const totalPages = Math.ceil(getFilteredData().length / PAGE_SIZE);
  if (currentPage < totalPages) {
    currentPage += 1;
    renderTable();
  }
});

// ---- Category Filter Chip ----
clearFilterBtn.addEventListener('click', () => {
  activeCategoryFilter = null;
  categoryFilterChip.classList.add('hidden');
  restoreFilterBtn.classList.remove('hidden');
  currentPage = 1;
  renderTable();
});

restoreFilterBtn.addEventListener('click', () => {
  activeCategoryFilter = 'Schedule';
  categoryFilterChip.classList.remove('hidden');
  restoreFilterBtn.classList.add('hidden');
  currentPage = 1;
  renderTable();
});

// ---- CSV Parsing & Upload (API_CONTRACT: POST /api/admin/upload/timetable & /catalog) ----
function formatFileSize(bytes) {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${Math.round(kb)} KB`;
  return `${(kb / 1024).toFixed(1)} MB`;
}

function parseCsvLine(line) {
  const result = [];
  let current = '';
  let inQuotes = false;

  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (ch === '"') {
      inQuotes = !inQuotes;
    } else if (ch === ',' && !inQuotes) {
      result.push(current.trim());
      current = '';
    } else {
      current += ch;
    }
  }
  result.push(current.trim());
  return result;
}

function parseCsvText(csvText) {
  const lines = csvText
    .replace(/^\uFEFF/, '')
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);

  if (lines.length < 2) return [];

  const headers = parseCsvLine(lines[0]).map((h) => h.toLowerCase());
  const idx = (...names) => headers.findIndex((h) => names.includes(h));

  const codeIdx = idx('code', 'course_code', 'subject');
  const nameIdx = idx('name', 'course_name', 'title');
  const daysIdx = idx('days', 'day');
  const startIdx = idx('start', 'start_time');
  const endIdx = idx('end', 'end_time');
  const roomIdx = idx('room', 'hall');
  const catIdx = idx('category', 'type');
  const creditsIdx = idx('credits', 'credit_hours');

  return lines
    .slice(1)
    .map((line) => {
      const cols = parseCsvLine(line);
      const code = codeIdx >= 0 ? cols[codeIdx] : cols[0];
      const name = nameIdx >= 0 ? cols[nameIdx] : '';
      const subject = name && code && name !== code ? `${code} — ${name}` : name || code || 'Untitled';
      const days = daysIdx >= 0 ? cols[daysIdx] : '';
      const start = startIdx >= 0 ? cols[startIdx] : '';
      const end = endIdx >= 0 ? cols[endIdx] : '';
      const time = start && end ? `${start}–${end}` : daysIdx >= 0 ? 'Timeless' : `${creditsIdx >= 0 ? cols[creditsIdx] : '—'} cr`;
      const room = roomIdx >= 0 ? cols[roomIdx] || 'Timeless / TBA' : 'Catalog';
      const category = catIdx >= 0 && cols[catIdx] ? cols[catIdx] : 'Schedule';
      return {
        subject,
        day: days || (daysIdx >= 0 ? 'Timeless' : '—'),
        time,
        room,
        category,
      };
    })
    .filter((row) => row.subject);
}

async function handleCsvFile(file) {
  if (!file) return;

  if (!file.name.toLowerCase().endsWith('.csv')) {
    showToast('Please select a valid .csv file.');
    return;
  }

  const isCatalog = file.name.toLowerCase().includes('catalog');
  const endpoint = isCatalog ? '/admin/upload/catalog' : '/admin/upload/timetable';

  fileNameEl.textContent = file.name;
  fileSizeEl.textContent = formatFileSize(file.size);
  importStatusBadge.classList.remove('hidden');
  importStatusText.textContent = 'Importing...';

  try {
    const formData = new FormData();
    formData.append('file', file);

    const result = await ApiClient.request(endpoint, {
      method: 'POST',
      body: formData,
    });

    const text = await file.text();
    const parsed = parseCsvText(text);
    if (parsed.length > 0) {
      scheduleData = parsed;
      activeCategoryFilter = null;
      categoryFilterChip.classList.add('hidden');
      restoreFilterBtn.classList.remove('hidden');
      currentPage = 1;
      renderTable();
    }

    fileCheckBadge.classList.remove('hidden');
    importStatusText.textContent = 'Imported';
    const loadedCount = result.sectionsLoaded ?? result.coursesLoaded ?? parsed.length;
    showToast(`Imported ${loadedCount} entries from ${file.name}`);
  } catch (err) {
    fileCheckBadge.classList.add('hidden');
    importStatusText.textContent = 'Rejected';
    showToast(err.message || 'CSV upload failed.');
  }
}

async function loadActiveDatasets() {
  if (!ApiClient.getToken()) return;
  try {
    const active = await ApiClient.request('/admin/datasets/active', { method: 'GET' });
    if (active?.timetable?.fileName) {
      fileNameEl.textContent = active.timetable.fileName;
      fileSizeEl.textContent = `${active.timetable.count ?? active.timetable.sectionCount ?? 0} sections`;
      fileCheckBadge.classList.remove('hidden');
      importStatusBadge.classList.remove('hidden');
      importStatusText.textContent = 'Imported';
    }
  } catch {
    // Active dataset check is optional when unauthenticated
  }
}

uploadCsvBtn.addEventListener('click', () => csvFileInput.click());
browseLinkBtn.addEventListener('click', () => csvFileInput.click());

csvFileInput.addEventListener('change', (e) => {
  const file = e.target.files?.[0];
  handleCsvFile(file);
  csvFileInput.value = '';
});

dropzone.addEventListener('dragover', (e) => {
  e.preventDefault();
  dropzone.classList.add('drag-over');
});

dropzone.addEventListener('dragleave', () => {
  dropzone.classList.remove('drag-over');
});

dropzone.addEventListener('drop', (e) => {
  e.preventDefault();
  dropzone.classList.remove('drag-over');
  const file = e.dataTransfer?.files?.[0];
  handleCsvFile(file);
});

renderTable();
loadActiveDatasets();
