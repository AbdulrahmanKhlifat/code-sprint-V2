# Smart Registration Advisor

An intelligent, deterministic university registration advisor built for the 5-hour hackathon. It ingests dynamic course catalogs and timetables, parses student study plans (PDF/images) with server-side PII redaction, answers Arabic/English regulation questions with verbatim guide quotes, and generates up to 3 verified, rule-compliant schedules breaking zero rules (`R1–R9`).

> The system only suggests and explains schedules — it never registers students directly. All datasets in `data/` are loaded dynamically without modification.

---

## Run the Project (5 Steps)

1. **Clone the repository:**
   ```bash
   git clone https://github.com/AbdulrahmanKhlifat/code-sprint-V2.git
   cd code-sprint-V2
   ```

2. **Configure environment variables:**
   Copy `backend/.env.example` to `backend/.env` and fill in your PostgreSQL/Supabase `DATABASE_URL`, a 32+ char `JWT_SECRET`, and optional `GEMINI_API_KEY` (for Vision OCR / LLM polish):
   ```bash
   cp backend/.env.example backend/.env
   ```

3. **Run the verification test suite (55 xUnit tests covering R1–R9, J1–J4, S1–S6):**
   ```bash
   dotnet test backend.Tests/backend.Tests.csproj
   ```

4. **Start the `.NET 10` backend API** (applies EF Core migrations automatically and listens on `http://localhost:5129`):
   ```bash
   cd backend
   dotnet run
   ```

5. **Serve the frontend UI** (in a second terminal from the repository root) and open **`http://localhost:5500`** in your browser:
   ```bash
   python -m http.server 5500 --directory frontend
   ```
   *(Swagger API explorer is available at `http://localhost:5129/swagger` and health check at `http://localhost:5129/api/health`.)*

---

## Key Capabilities
- **J1 Dynamic Admin CSV Upload:** Accepts any `catalog.csv` and `timetable.csv` with zero code changes, rejects swapped/malformed CSVs, preserves timeless sections, tracks seats (`0` = full, empty = unknown), and resolves same-name / different-code aliases.
- **J2 Study Plan Upload & Confirmation:** Parses standard PDFs (`s1001-plan.pdf` -> `2.87` GPA / `50` hrs, `s1002-plan.pdf` -> `3.45` / `79` hrs), dual-column Arabic reports (`report-sample/plan-report.pdf` -> `2.83` / `110/132` hrs, `"تدرس"` in-progress), and images (with server-side header PII cropping). Plans remain locked in `draft` until explicitly confirmed.
- **J3 Eligibility & J4 Deterministic Scheduler:** Classifies Allowed, Conditional (`"تدرس"` prereq), and Blocked courses with guide citations, and builds up to 3 reproducible schedules satisfying all 9 rules (`R1–R9`), hard conditions, soft preferences, and partial-hour fallbacks.
- **Safety & Privacy (`S1–S6`):** Verbatim guide quote substring checks (`S1`), explicit out-of-scope refusals (`S2`), server-side JWT `403` student isolation (`S3`), mandatory PII stripping & audit log at `/api/audit/ai-outbound` (`S4`), Arabic/English prompt-injection defense (`S5`), and Arabic orthographic normalization (`S6`).
