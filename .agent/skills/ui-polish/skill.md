---
name: ui-polish
description: Build clean, modern, demo-ready frontend interfaces that avoid generic AI aesthetics. Use when creating or styling UI components and pages.
---

# Hackathon UI Polish

## Anti-Generic Rules
- **Avoid AI Clichés:** Do NOT use default purple/indigo gradients, glowing neon borders, or generic emoji icons.
- **Typography & Spacing:** Use clean sans-serif fonts (e.g., Inter, Cairo for Arabic), generous whitespace, and clear visual hierarchy.
- **Color Palette:** Stick to 1 neutral background (light or crisp dark), 1 primary brand color, and 1 accent color for CTAs.

## Demo-Ready Standards
- **Realistic Seed Data:** Never render empty states, "Lorem Ipsum", or "User 1". Populate dashboards, tables, and cards with realistic domain-specific data.
- **Micro-Interactions:** Add subtle hover states, loading skeletons/spinners, and toast notifications for actions (Save, Submit, Error) so the demo feels alive.
- **Arabic / RTL Support (if needed):** If the UI is in Arabic, enforce `dir="rtl"` on the root container and use logical Tailwind classes (`ms-`, `me-`, `ps-`, `pe-`).