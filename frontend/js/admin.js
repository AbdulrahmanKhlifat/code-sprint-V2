const PAGE_SIZE = 6;

const htmlEl = document.documentElement;
const darkModeToggle = document.getElementById('darkModeToggle');
const langToggle = document.getElementById('langToggle');
const logoutBtn = document.getElementById('logoutBtn');
const activeTermBadge = document.getElementById('activeTermBadge');

const tabDatasets = document.getElementById('tabDatasets');
const tabAudit = document.getElementById('tabAudit');
const viewDatasets = document.getElementById('viewDatasets');
const viewAudit = document.getElementById('viewAudit');

const validationAlert = document.getElementById('validationAlert');
const validationAlertTitle = document.getElementById('validationAlertTitle');
const validationAlertDesc = document.getElementById('validationAlertDesc');
const closeValidationAlert = document.getElementById('closeValidationAlert');

const kpiCatalogCount = document.getElementById('kpiCatalogCount');
const kpiCatalogSub = document.getElementById('kpiCatalogSub');
const kpiTimetableCount = document.getElementById('kpiTimetableCount');
const kpiTimetableSub = document.getElementById('kpiTimetableSub');
const kpiGuideCount = document.getElementById('kpiGuideCount');
const kpiGuideSub = document.getElementById('kpiGuideSub');

const catalogDropzone = document.getElementById('catalogDropzone');
const catalogFileInput = document.getElementById('catalogFileInput');
const uploadCatalogBtn = document.getElementById('uploadCatalogBtn');
const catalogFileName = document.getElementById('catalogFileName');
const catalogFileMeta = document.getElementById('catalogFileMeta');
const catalogStatusBadge = document.getElementById('catalogStatusBadge');

const timetableDropzone = document.getElementById('timetableDropzone');
const timetableFileInput = document.getElementById('timetableFileInput');
const uploadTimetableBtn = document.getElementById('uploadTimetableBtn');
const timetableFileName = document.getElementById('timetableFileName');
const timetableFileMeta = document.getElementById('timetableFileMeta');
const timetableStatusBadge = document.getElementById('timetableStatusBadge');

const sectionSearchInput = document.getElementById('sectionSearchInput');
const filterButtons = Array.from(document.querySelectorAll('.filter-pill'));
const scheduleTableBody = document.getElementById('scheduleTableBody');
const entriesSummary = document.getElementById('entriesSummary');
const prevPageBtn = document.getElementById('prevPageBtn');
const nextPageBtn = document.getElementById('nextPageBtn');
const pageIndicator = document.getElementById('pageIndicator');

const auditTableBody = document.getElementById('auditTableBody');
const refreshAuditBtn = document.getElementById('refreshAuditBtn');
const toastContainer = document.getElementById('toastContainer');

const I18N = {
  en: {
    brandName: 'Smart Registration Advisor',
    brandSub: 'Academic Schedule & Guide Assistant',
    darkMode: 'Dark Mode',
    signOut: 'Sign Out',
    adminTitle: 'Admin Dashboard',
    adminSubtitle: 'Dynamic Course Catalog & Timetable Ingestion (Zero Code Changes)',
    tabDatasets: 'Catalog & Timetable',
    tabAudit: 'S4 AI Privacy Audit',
    privacyWall:
      'Privacy Wall Enforced (S3/S4): Admins manage public catalogs, timetables, and redacted AI logs only. Student academic plans, grades, and university numbers are strictly blocked (403 Forbidden).',
    kpiCatalog: 'Active Catalog',
    kpiTimetable: 'Active Timetable',
    kpiGuide: 'Registration Guide',
    kpiPrivacy: 'S4 Privacy Guard',
    catalogCardTitle: '1. Course Catalog CSV',
    catalogCardSub: 'Credits, prerequisites, corequisites & difficulty (1–5)',
    uploadCatalog: 'Upload Catalog',
    timetableCardTitle: '2. Term Timetable CSV',
    timetableCardSub: 'Sections, days, times, rooms, seats & alias mapping',
    uploadTimetable: 'Upload Timetable',
    previewTitle: 'Imported Term Timetable Preview',
    previewSub: 'Verified sections active for this term (timeless sections & seat limits preserved)',
    colCode: 'Code',
    colCourse: 'Course Name',
    colSec: 'Sec',
    colDaysTime: 'Days & Time',
    colRoom: 'Room',
    colSeats: 'Seats',
    colStatus: 'Status',
    auditTitle: 'S4 Outbound AI Privacy Audit Log (GET /api/audit/ai-outbound)',
    auditSub:
      'Inspect the last 20 sanitized outbound payloads — proving zero student names, IDs, phones, or HU report URLs ever leave the server',
    refreshAudit: 'Refresh Log',
  },
  ar: {
    brandName: 'المرشد الذكي للتسجيل',
    brandSub: 'مساعد الجدول الدراسي ودليل التسجيل',
    darkMode: 'الوضع الداكن',
    signOut: 'تسجيل الخروج',
    adminTitle: 'لوحة تحكم الإدارة',
    adminSubtitle: 'رفع خطط المواد والجدول الدراسي ديناميكياً دون أي تعديل على الكود',
    tabDatasets: 'الدليل والجدول الدراسي',
    tabAudit: 'سجل خصوصية الذكاء الاصطناعي (S4)',
    privacyWall:
      'جدار الخصوصية مفعّل (S3/S4): يقتصر دور الإدارة على رفع كتالوج المواد والجدول الدراسي وسجلات التدقيق المنقّاة فقط. خطط الطلاب وعلاماتهم وأرقامهم الجامعية محجوبة تماماً (403 Forbidden).',
    kpiCatalog: 'كتالوج المواد النشط',
    kpiTimetable: 'الجدول الدراسي النشط',
    kpiGuide: 'دليل التسجيل',
    kpiPrivacy: 'حماية الخصوصية (S4)',
    catalogCardTitle: '1. ملف كتالوج المواد (catalog.csv)',
    catalogCardSub: 'الساعات، المتطلبات السابقة والمتزامنة، ودرجة الصعوبة (1–5)',
    uploadCatalog: 'رفع الكتالوج',
    timetableCardTitle: '2. ملف الجدول الدراسي (timetable.csv)',
    timetableCardSub: 'الشعب، الأيام، الأوقات، القاعات، المقاعد وربط الرموز البديلة',
    uploadTimetable: 'رفع الجدول',
    previewTitle: 'معاينة الشعب المستوردة للفصل الحالي',
    previewSub: 'الشعب المعتمدة للفصل الحالي مع حفظ الشعب بدون وقت وحدود المقاعد',
    colCode: 'الرمز',
    colCourse: 'اسم المادة',
    colSec: 'الشعبة',
    colDaysTime: 'الأيام والوقت',
    colRoom: 'القاعة',
    colSeats: 'المقاعد',
    colStatus: 'الحالة',
    auditTitle: 'سجل تدقيق خصوصية الطلبات الصادرة (GET /api/audit/ai-outbound)',
    auditSub: 'عرض آخر 20 طلباً منقّى لإثبات عدم خروج أي اسم طالب أو رقم جامعي أو رابط تقرير إلى نماذج الذكاء الاصطناعي',
    refreshAudit: 'تحديث السجل',
  },
};

// Live rows loaded exclusively from the backend database (zero hardcoded fake rows)
let sectionRows = [];
let catalogRows = [];
let previewMode = 'timetable'; // 'timetable' | 'catalog'

let currentLang = localStorage.getItem('lang') === 'ar' ? 'ar' : 'en';
let currentFilter = 'all';
let searchQuery = '';
let currentPage = 1;
let searchDebounce = null;

function applyLanguage(lang) {
  currentLang = lang;
  localStorage.setItem('lang', lang);
  htmlEl.lang = lang;
  htmlEl.dir = lang === 'ar' ? 'rtl' : 'ltr';
  const dict = I18N[lang];
  document.querySelectorAll('[data-i18n]').forEach((el) => {
    const key = el.getAttribute('data-i18n');
    if (dict[key]) el.textContent = dict[key];
  });
}

applyLanguage(currentLang);
langToggle.addEventListener('click', () => applyLanguage(currentLang === 'en' ? 'ar' : 'en'));

// ---- Dark Mode ----
function applyTheme(isDark) {
  htmlEl.classList.toggle('dark', isDark);
  darkModeToggle.setAttribute('aria-checked', String(isDark));
  localStorage.setItem('theme', isDark ? 'dark' : 'light');
}
if (localStorage.getItem('theme') === 'dark') applyTheme(true);
darkModeToggle.addEventListener('click', () => applyTheme(!htmlEl.classList.contains('dark')));

logoutBtn.addEventListener('click', () => {
  ApiClient.clearAuth();
  localStorage.removeItem('huSessionToken');
  window.location.href = 'index.html';
});

// ---- Toast & Validation Alert ----
function showToast(text) {
  const toast = document.createElement('div');
  toast.className = 'toast';
  toast.textContent = text;
  toastContainer.appendChild(toast);
  setTimeout(() => toast.remove(), 3500);
}

function showValidationError(code, message) {
  validationAlertTitle.textContent = `J1 Upload Validation Guard — ${code || 'INVALID_CSV'} (HTTP 400)`;
  validationAlertDesc.textContent = message;
  validationAlert.classList.remove('hidden');
}

closeValidationAlert.addEventListener('click', () => validationAlert.classList.add('hidden'));

// ---- Tabs ----
function switchTab(tab) {
  const isDatasets = tab === 'datasets';
  tabDatasets.classList.toggle('active', isDatasets);
  tabDatasets.setAttribute('aria-selected', String(isDatasets));
  tabAudit.classList.toggle('active', !isDatasets);
  tabAudit.setAttribute('aria-selected', String(!isDatasets));
  viewDatasets.classList.toggle('hidden', !isDatasets);
  viewAudit.classList.toggle('hidden', isDatasets);
  if (!isDatasets) loadAuditLog();
}

tabDatasets.addEventListener('click', () => switchTab('datasets'));
tabAudit.addEventListener('click', () => switchTab('audit'));

// ---- Table Filtering, Debounced Search & Pagination ----
function escapeHtml(text) {
  const div = document.createElement('div');
  div.textContent = String(text ?? '');
  return div.innerHTML;
}

function badgeClassForStatus(status) {
  if (status === 'open') return 'badge-success';
  if (status === 'full') return 'badge-error';
  if (status === 'timeless' || status === 'alias') return 'badge-info';
  return 'badge-neutral';
}

const modeTimetableBtn = document.getElementById('modeTimetableBtn');
const modeCatalogBtn = document.getElementById('modeCatalogBtn');
const previewTableHead = document.getElementById('previewTableHead');
const previewTableTitle = document.getElementById('previewTableTitle');

function getFilteredRows() {
  const source = previewMode === 'catalog' ? catalogRows : sectionRows;
  return source.filter((row) => {
    if (previewMode === 'timetable') {
      if (currentFilter === 'timeless' && row.status !== 'timeless') return false;
      if (currentFilter === 'full' && row.status !== 'full') return false;
    }
    if (searchQuery) {
      const q = searchQuery.toLowerCase();
      return (
        String(row.code || '').toLowerCase().includes(q) ||
        String(row.name || '').toLowerCase().includes(q) ||
        String(row.room || row.category || '').toLowerCase().includes(q)
      );
    }
    return true;
  });
}

function renderTable() {
  const isCatalog = previewMode === 'catalog';
  filterButtons.forEach((b) => {
    if (b.hasAttribute('data-filter')) {
      b.classList.toggle('hidden', isCatalog);
    }
  });

  if (previewTableHead) {
    previewTableHead.innerHTML = isCatalog
      ? `<tr><th>Code</th><th>Course Name</th><th>Credits</th><th>Prerequisites</th><th>Difficulty</th><th>Category</th></tr>`
      : `<tr><th>Code</th><th>Course Name</th><th>Sec</th><th>Days &amp; Time</th><th>Room</th><th>Seats</th><th>Status</th></tr>`;
  }

  if (previewTableTitle) {
    previewTableTitle.textContent = isCatalog
      ? (currentLang === 'ar' ? `مواد الكتالوج المحمّلة (${catalogRows.length})` : `Active Catalog Courses (${catalogRows.length})`)
      : (currentLang === 'ar' ? `الشعب الدراسية المحمّلة (${sectionRows.length})` : `Active Term Timetable Sections (${sectionRows.length})`);
  }

  const filtered = getFilteredRows();
  const total = filtered.length;
  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  if (currentPage > totalPages) currentPage = totalPages;

  const start = (currentPage - 1) * PAGE_SIZE;
  const end = Math.min(start + PAGE_SIZE, total);
  const pageItems = filtered.slice(start, end);

  if (pageItems.length === 0) {
    scheduleTableBody.innerHTML = `
      <tr>
        <td colspan="${isCatalog ? 6 : 7}" style="text-align:center; padding:28px; color:var(--text-muted);">
          ${isCatalog ? 'No catalog courses loaded yet. Upload catalog.csv as Admin.' : 'No timetable sections loaded yet. Upload timetable.csv as Admin.'}
        </td>
      </tr>`;
    entriesSummary.textContent = `Showing 0 of 0 ${isCatalog ? 'courses' : 'sections'}`;
  } else if (isCatalog) {
    scheduleTableBody.innerHTML = pageItems
      .map(
        (r) => `
        <tr>
          <td class="cell-code" dir="ltr">${escapeHtml(r.code)}</td>
          <td class="cell-course">${escapeHtml(r.name)}</td>
          <td>${escapeHtml(String(r.credits))}</td>
          <td dir="ltr">${escapeHtml(r.prerequisites || '—')}</td>
          <td><span class="badge ${r.difficulty >= 4 ? 'badge-error' : 'badge-info'}">${escapeHtml(String(r.difficulty))} / 5</span></td>
          <td><span class="badge badge-neutral">${escapeHtml(r.category || 'general')}</span></td>
        </tr>`
      )
      .join('');
    entriesSummary.textContent = `Showing ${start + 1}–${end} of ${total} catalog courses (live from DB)`;
  } else {
    scheduleTableBody.innerHTML = pageItems
      .map(
        (r) => `
        <tr>
          <td class="cell-code" dir="ltr">${escapeHtml(r.code)}</td>
          <td class="cell-course">${escapeHtml(r.name)}</td>
          <td>${escapeHtml(r.sec)}</td>
          <td dir="ltr">${escapeHtml(r.daysTime)}</td>
          <td>${escapeHtml(r.room)}</td>
          <td>${escapeHtml(r.seats)}</td>
          <td><span class="badge ${badgeClassForStatus(r.status)}">${escapeHtml(r.statusLabel)}</span></td>
        </tr>`
      )
      .join('');
    entriesSummary.textContent = `Showing ${start + 1}–${end} of ${total} sections (live from DB) · Zero student PII stored`;
  }

  pageIndicator.textContent = `Page ${currentPage} / ${totalPages}`;
  prevPageBtn.disabled = currentPage <= 1;
  nextPageBtn.disabled = currentPage >= totalPages;
}

if (modeTimetableBtn && modeCatalogBtn) {
  modeTimetableBtn.addEventListener('click', () => {
    previewMode = 'timetable';
    modeTimetableBtn.classList.add('active');
    modeCatalogBtn.classList.remove('active');
    currentPage = 1;
    renderTable();
  });
  modeCatalogBtn.addEventListener('click', () => {
    previewMode = 'catalog';
    modeCatalogBtn.classList.add('active');
    modeTimetableBtn.classList.remove('active');
    currentPage = 1;
    renderTable();
  });
}

sectionSearchInput.addEventListener('input', (e) => {
  clearTimeout(searchDebounce);
  searchDebounce = setTimeout(() => {
    searchQuery = e.target.value.trim();
    currentPage = 1;
    renderTable();
  }, 300);
});

filterButtons.forEach((btn) => {
  btn.addEventListener('click', () => {
    filterButtons.forEach((b) => b.classList.remove('active'));
    btn.classList.add('active');
    currentFilter = btn.getAttribute('data-filter') || 'all';
    currentPage = 1;
    renderTable();
  });
});

prevPageBtn.addEventListener('click', () => {
  if (currentPage > 1) { currentPage--; renderTable(); }
});
nextPageBtn.addEventListener('click', () => {
  const totalPages = Math.max(1, Math.ceil(getFilteredRows().length / PAGE_SIZE));
  if (currentPage < totalPages) { currentPage++; renderTable(); }
});

// ---- CSV Client Preview Parser ----
function parseCsvLine(line) {
  const res = [];
  let cur = '';
  let inQuotes = false;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (ch === '"') inQuotes = !inQuotes;
    else if (ch === ',' && !inQuotes) { res.push(cur.trim()); cur = ''; }
    else cur += ch;
  }
  res.push(cur.trim());
  return res;
}

function parseTimetablePreview(csvText) {
  const lines = csvText.replace(/^\uFEFF/, '').split(/\r?\n/).map((l) => l.trim()).filter(Boolean);
  if (lines.length < 2) return [];
  const headers = parseCsvLine(lines[0]).map((h) => h.toLowerCase());
  const idx = (...names) => headers.findIndex((h) => names.includes(h));

  const codeI = idx('code', 'course_code', 'coursecode');
  const nameI = idx('name', 'course_name', 'coursename', 'title');
  const secI = idx('section', 'sec', 'section_number');
  const daysI = idx('days', 'day');
  const startI = idx('start', 'start_time', 'starttime');
  const endI = idx('end', 'end_time', 'endtime');
  const roomI = idx('room', 'hall');
  const seatsI = idx('seats', 'seats_available', 'available_seats');

  return lines.slice(1).map((line) => {
    const cols = parseCsvLine(line);
    const code = codeI >= 0 ? cols[codeI] : cols[0] || '—';
    const name = nameI >= 0 ? cols[nameI] : code;
    const sec = secI >= 0 ? cols[secI] || '1' : '1';
    const days = daysI >= 0 ? cols[daysI] : '';
    const start = startI >= 0 ? cols[startI] : '';
    const end = endI >= 0 ? cols[endI] : '';
    const isTimeless = !days && !start;
    const daysTime = isTimeless ? 'No fixed time (No clash)' : `${days}${start && end ? ` · ${start}–${end}` : ''}`;
    const room = roomI >= 0 ? cols[roomI] || 'TBA' : 'TBA';
    const rawSeat = seatsI >= 0 ? cols[seatsI] : '';

    let status = 'open';
    let statusLabel = 'Open';
    let seats = rawSeat || 'Unknown';

    if (isTimeless) {
      status = 'timeless';
      statusLabel = 'Timeless';
      seats = rawSeat || 'Open';
    } else if (rawSeat === '0') {
      status = 'full';
      statusLabel = 'Full (R5)';
      seats = '0';
    } else if (!rawSeat) {
      status = 'unknown';
      statusLabel = 'Seat Unknown';
      seats = 'Unknown';
    }

    return { code, name, sec, daysTime, room, seats, status, statusLabel };
  });
}

// ---- Upload Handlers (J1: Catalog & Timetable) ----
async function uploadDataset(kind, file) {
  if (!file) return;
  if (!checkAdminSession()) {
    showToast(
      currentLang === 'ar'
        ? 'يلزم تسجيل الدخول بحساب مسؤول (admin@northfield.edu) لرفع الملفات.'
        : 'Please sign in as Admin (admin@northfield.edu) before uploading CSV files.'
    );
    return;
  }
  if (!file.name.toLowerCase().endsWith('.csv')) {
    showValidationError('INVALID_FILE_TYPE', 'Only .csv files are accepted for course catalogs and timetables.');
    return;
  }

  validationAlert.classList.add('hidden');
  const isCatalog = kind === 'catalog';
  const endpoint = isCatalog ? '/admin/upload/catalog' : '/admin/upload/timetable';
  const btn = isCatalog ? uploadCatalogBtn : uploadTimetableBtn;
  const badge = isCatalog ? catalogStatusBadge : timetableStatusBadge;
  const nameEl = isCatalog ? catalogFileName : timetableFileName;
  const metaEl = isCatalog ? catalogFileMeta : timetableFileMeta;

  btn.disabled = true;
  badge.className = 'badge badge-info';
  badge.textContent = 'Uploading...';

  try {
    const formData = new FormData();
    formData.append('file', file);

    const res = await ApiClient.request(endpoint, { method: 'POST', body: formData });

    nameEl.textContent = file.name;
    badge.className = 'badge badge-success';
    badge.textContent = 'Loaded';

    if (isCatalog) {
      const count = res.coursesLoaded ?? 0;
      metaEl.textContent = `${count} courses · Schema verified`;
      kpiCatalogCount.textContent = `${count} Courses`;
      kpiCatalogSub.textContent = `${file.name} · Just uploaded`;
      await loadLiveTables();
      previewMode = 'catalog';
      if (modeCatalogBtn && modeTimetableBtn) {
        modeCatalogBtn.classList.add('active');
        modeTimetableBtn.classList.remove('active');
      }
      currentPage = 1;
      renderTable();
      showToast(`Catalog uploaded: ${count} courses loaded.`);
    } else {
      const count = res.sectionsLoaded ?? 0;
      const timeless = res.timelessSectionsCount ?? 0;
      const aliases = res.aliasMappings?.length ?? 0;
      metaEl.textContent = `${count} sections · ${timeless} timeless · ${aliases} aliases`;
      kpiTimetableCount.textContent = `${count} Sections`;
      kpiTimetableSub.textContent = `${file.name} · ${timeless} timeless`;
      await loadLiveTables();
      previewMode = 'timetable';
      if (modeTimetableBtn && modeCatalogBtn) {
        modeTimetableBtn.classList.add('active');
        modeCatalogBtn.classList.remove('active');
      }
      currentPage = 1;
      renderTable();
      showToast(`Timetable uploaded: ${count} sections loaded (${timeless} timeless preserved).`);
    }

    if (res.termCode) {
      activeTermBadge.textContent = `Term ${res.termCode} · Active`;
    }
  } catch (err) {
    badge.className = 'badge badge-error';
    badge.textContent = 'Rejected';
    if (err.status === 401 || err.status === 403) {
      showValidationError(
        err.status === 403 ? 'ADMIN_ROLE_REQUIRED (HTTP 403)' : 'SIGN_IN_REQUIRED (HTTP 401)',
        currentLang === 'ar'
          ? 'رفع ملفات دليل المواد والجدول متاح لحساب المسؤول (Admin) فقط. يرجى تسجيل الدخول بحساب المسؤول (admin@northfield.edu).'
          : 'Uploading catalogs and timetables requires an Admin account (e.g. admin@northfield.edu). Click "Sign In as Admin" above to switch accounts.'
      );
      checkAdminSession();
    } else {
      showValidationError(err.code || 'UPLOAD_REJECTED', err.message || 'File validation failed.');
    }
    showToast(err.message || 'CSV upload rejected.');
  } finally {
    btn.disabled = false;
  }
}

function wireDropzone(dropzone, input, btn, kind) {
  btn.addEventListener('click', () => input.click());
  input.addEventListener('change', (e) => {
    uploadDataset(kind, e.target.files?.[0]);
    input.value = '';
  });
  dropzone.addEventListener('dragover', (e) => {
    e.preventDefault();
    dropzone.classList.add('drag-over');
  });
  dropzone.addEventListener('dragleave', () => dropzone.classList.remove('drag-over'));
  dropzone.addEventListener('drop', (e) => {
    e.preventDefault();
    dropzone.classList.remove('drag-over');
    uploadDataset(kind, e.dataTransfer?.files?.[0]);
  });
}

wireDropzone(catalogDropzone, catalogFileInput, uploadCatalogBtn, 'catalog');
wireDropzone(timetableDropzone, timetableFileInput, uploadTimetableBtn, 'timetable');

// ---- Load Live Active Datasets (GET /api/admin/datasets/active) ----
async function loadActiveDatasets() {
  if (!ApiClient.getToken()) return;
  try {
    const active = await ApiClient.request('/admin/datasets/active', { method: 'GET' });
    if (active?.termCode) activeTermBadge.textContent = `Term ${active.termCode} · Active`;
    if (active?.catalog) {
      const cCount = active.catalog.courseCount ?? active.catalog.count ?? 0;
      catalogFileName.textContent = active.catalog.fileName || 'catalog.csv';
      catalogFileMeta.textContent = `${cCount} courses · Active in DB`;
      kpiCatalogCount.textContent = `${cCount} Courses`;
      kpiCatalogSub.textContent = `${active.catalog.fileName || 'catalog.csv'} · Active`;
    }
    if (active?.timetable) {
      const sCount = active.timetable.sectionCount ?? active.timetable.count ?? 0;
      const tCount = active.timetable.timelessCount ?? 0;
      timetableFileName.textContent = active.timetable.fileName || 'timetable.csv';
      timetableFileMeta.textContent = `${sCount} sections · ${tCount} timeless`;
      kpiTimetableCount.textContent = `${sCount} Sections`;
      kpiTimetableSub.textContent = `${active.timetable.fileName || 'timetable.csv'} · ${tCount} timeless`;
    }
    if (active?.guide) {
      kpiGuideCount.textContent = `${active.guide.articleCount ?? 20} Articles`;
      kpiGuideSub.textContent = `${active.guide.pageCount ?? 8} pages · ${active.guide.loaded ? 'Loaded' : 'Not loaded'}`;
    }
  } catch {
    // Keep demo preview metrics when backend is offline
  }
}

// ---- Load S4 AI Outbound Privacy Audit Log (GET /api/audit/ai-outbound) ----
function renderAuditRows(entries) {
  auditTableBody.innerHTML = entries
    .map((e) => {
      const ts = (e.timestamp || '').replace('T', ' ').slice(0, 19);
      const stripped = `${e.piiTokensStripped ?? 0} stripped`;
      return `
        <tr>
          <td style="white-space:nowrap;">${escapeHtml(ts)}</td>
          <td><span class="badge badge-info">${escapeHtml(e.operation || 'AI_CALL')}</span></td>
          <td><span class="badge badge-success">${escapeHtml(stripped)}</span></td>
          <td class="cell-mono">${escapeHtml(e.sanitizedPayloadPreview || '')}</td>
        </tr>`;
    })
    .join('');
}

async function loadLiveTables() {
  const user = ApiClient.getCurrentUser();
  if (!ApiClient.getToken() || (user?.role || '').toLowerCase() !== 'admin') return;

  try {
    const [courses, sections] = await Promise.all([
      ApiClient.request('/admin/courses', { method: 'GET' }),
      ApiClient.request('/admin/sections', { method: 'GET' }),
    ]);

    catalogRows = Array.isArray(courses) ? courses : [];
    sectionRows = (Array.isArray(sections) ? sections : []).map((s) => {
      const isAlias = s.matchedCatalogCode && s.matchedCatalogCode !== s.courseCode;
      const code = isAlias ? `${s.courseCode} → ${s.matchedCatalogCode}` : s.courseCode;
      const daysTime = s.isTimeless
        ? 'No fixed time (No clash)'
        : `${(s.days || '').replace(/\|/g, ' / ')} · ${s.startTime || ''}–${s.endTime || ''}`;

      let status = 'open';
      let statusLabel = 'Open';
      let seats = s.seats != null ? String(s.seats) : 'Unknown';

      if (s.isTimeless) {
        status = isAlias ? 'alias' : 'timeless';
        statusLabel = isAlias ? 'Timeless (Alias)' : 'Timeless';
        seats = s.seats != null ? String(s.seats) : 'Open';
      } else if (s.seats === 0) {
        status = 'full';
        statusLabel = 'Full (R5)';
        seats = '0';
      } else if (s.seats == null) {
        status = 'unknown';
        statusLabel = 'Seat Unknown';
      }

      return {
        code,
        name: s.courseName || s.courseCode,
        sec: s.sectionNumber || '1',
        daysTime,
        room: s.room || (s.isTimeless ? '—' : 'TBA'),
        seats,
        status,
        statusLabel,
      };
    });

    if (modeTimetableBtn) modeTimetableBtn.textContent = `Sections (${sectionRows.length})`;
    if (modeCatalogBtn) modeCatalogBtn.textContent = `Catalog Courses (${catalogRows.length})`;
    renderTable();
  } catch {
    renderTable();
  }
}

async function loadAuditLog() {
  try {
    const res = await ApiClient.request('/audit/ai-outbound', { method: 'GET' });
    const entries = res?.entries || [];
    if (entries.length === 0) {
      auditTableBody.innerHTML = `<tr><td colspan="4" style="text-align:center; padding:24px; color:var(--text-muted);">No outbound AI payloads recorded yet.</td></tr>`;
      return;
    }
    renderAuditRows(entries);
  } catch {
    auditTableBody.innerHTML = `<tr><td colspan="4" style="text-align:center; padding:24px; color:var(--text-muted);">Unable to load audit log.</td></tr>`;
  }
}

refreshAuditBtn.addEventListener('click', async () => {
  await loadAuditLog();
  showToast(currentLang === 'ar' ? 'تم تحديث سجل الخصوصية.' : 'S4 Privacy Audit log refreshed.');
});

function checkAdminSession() {
  const banner = document.getElementById('adminAuthBanner');
  const titleEl = document.getElementById('adminAuthBannerTitle');
  const descEl = document.getElementById('adminAuthBannerDesc');
  const switchBtn = document.getElementById('switchToAdminBtn');
  if (!banner) return true;

  const user = ApiClient.getCurrentUser();
  const role = (user?.role || '').toLowerCase();
  const isAdmin = Boolean(ApiClient.getToken()) && role === 'admin';

  if (isAdmin) {
    banner.classList.add('hidden');
    return true;
  }

  banner.classList.remove('hidden');
  if (currentLang === 'ar') {
    titleEl.textContent = role ? `الحساب الحالي (${role}) لا يملك صلاحية المسؤول` : 'يلزم تسجيل الدخول بحساب مسؤول';
    descEl.textContent = 'رفع ملفات دليل المواد والجدول متاح فقط لحساب المسؤول (admin@northfield.edu). تم منع الرفع من الخادم (403 Forbidden) حمايةً للصلاحيات.';
    switchBtn.textContent = 'تسجيل الدخول كمسؤول';
  } else {
    titleEl.textContent = role ? `Signed in as "${role}" — Admin Role Required` : 'Admin Sign-In Required';
    descEl.textContent = 'Uploading catalogs and timetables requires an Admin account (admin@northfield.edu). Non-admin uploads are strictly blocked by the server (403 Forbidden).';
    switchBtn.textContent = 'Sign In as Admin';
  }

  switchBtn.onclick = () => {
    ApiClient.clearAuth();
    window.location.href = 'index.html';
  };
  return false;
}

// Initial render (100% live from backend DB)
checkAdminSession();
renderTable();
loadActiveDatasets();
loadLiveTables();
loadAuditLog();
