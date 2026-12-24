const API_BASE_URL = 'http://localhost:5129/api';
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

// ---- Toast Helper ----
function showToast(message) {
  toastEl.textContent = message;
  toastEl.classList.remove('hidden');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    toastEl.classList.add('hidden');
  }, 3200);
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

// ---- CSV Parsing & Upload ----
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
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean);

  if (lines.length === 0) return [];

  const firstRow = parseCsvLine(lines[0]).map((h) => h.toLowerCase());
  const hasHeader =
    firstRow.includes('subject') ||
    firstRow.includes('day') ||
    firstRow.includes('time') ||
    firstRow.includes('room');

  const dataLines = hasHeader ? lines.slice(1) : lines;

  return dataLines
    .map((line) => {
      const cols = parseCsvLine(line);
      return {
        subject: cols[0] || 'Untitled Subject',
        day: cols[1] || 'TBD',
        time: cols[2] || 'TBD',
        room: cols[3] || 'TBD',
        category: cols[4] || 'Schedule',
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

  fileNameEl.textContent = file.name;
  fileSizeEl.textContent = formatFileSize(file.size);
  importStatusBadge.classList.remove('hidden');
  importStatusText.textContent = 'Importing...';

  try {
    const text = await file.text();
    const parsed = parseCsvText(text);

    if (parsed.length > 0) {
      scheduleData = parsed;
      currentPage = 1;
      renderTable();
    }

    // Attempt backend upload if endpoint exists
    try {
      const formData = new FormData();
      formData.append('file', file);
      await fetch(`${API_BASE_URL}/schedule/import`, {
        method: 'POST',
        body: formData,
      });
    } catch {
      // Backend import endpoint optional during UI preview
    }

    fileCheckBadge.classList.remove('hidden');
    importStatusText.textContent = 'Imported';
    showToast(`Imported ${parsed.length || 0} rows from ${file.name}`);
  } catch {
    importStatusText.textContent = 'Error';
    showToast('Could not read the selected CSV file.');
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

// Initial render
renderTable();
