---
name: security-perf
description: Lightweight, hackathon-grade security and performance guardrails. Use when handling auth, API keys, database queries, external AI calls, or data-heavy UI components.
---

# Hackathon Security & Performance Guardrails

## Security (Zero-Disaster Baseline)
1. **No Hardcoded Secrets:** NEVER put API keys, DB connection strings, or JWT secrets in code. Always load from environment variables (`.env`) and ensure `.env` is in `.gitignore`.
2. **Safe Queries Only:** Always use ORM methods or parameterized queries. Never concatenate user input directly into SQL or shell commands.
3. **Clean Responses:** Never return password hashes, secret tokens, or internal server stack traces in API responses.
4. **Basic Input & Auth Checks:** Validate required fields on backend endpoints, and protect private routes with simple auth middleware if login exists.
5. **Safe AI Calls:** Always call paid AI APIs (OpenAI, Gemini, etc.) from the backend, never directly from the frontend client.

## Performance (Demo-Ready Speed)
1. **No N+1 Queries:** Eager-load related records (e.g., `Include` / joins) instead of querying the database inside a loop.
2. **Always Limit Lists:** Cap list/dashboard queries (e.g., `LIMIT 50` or pagination) so large tables never freeze the demo.
3. **Fast Perceived UI:**
   - Debounce search/filter inputs (300ms).
   - Avoid infinite `useEffect` / re-render loops.
   - Use loading skeletons or optimistic UI updates so every click feels instant.
4. **Resilient External/AI Calls:**
   - Set a timeout on external API calls so the app doesn't hang forever.
   - Stream AI responses (or show a clear progress indicator) instead of making the judge stare at a frozen screen.