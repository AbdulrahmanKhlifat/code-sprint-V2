---
name: quick-debug
description: Fast, surgical debugging under hackathon time pressure. Use when fixing errors, crashes, or broken integrations.
---

# Quick Debug Protocol

## Rules
1. **Read First, Edit Minimal:** Identify the exact root cause from the error message/stack trace before touching any code.
2. **Surgical Fixes Only:** Change the minimum number of lines required to fix the bug. Do NOT rewrite entire files or upgrade packages during debugging.
3. **Isolate & Verify:** After applying a fix, state the exact command or UI action needed to verify the bug is gone.
4. **3-Minute Rule:** If a library or integration bug isn't resolved in 2 attempts, propose the fastest workaround to keep the demo moving.