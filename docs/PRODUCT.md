# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

The same Avalonia client also ships as a desktop app (Windows, macOS). Its design language is the app's own, not per-OS native.

## Users

M29 Kreateam's staff. Project leads plan, quote and follow up jobs at a desktop in the office. Makers and designers also open the web app on a phone, in the workshop or at a customer, to report time, read the job and add status notes. Two roles: Admin (sees purchase prices and markup, manages users, columns and categories) and Anställd.

## Product Purpose

An internal production and project tool: customers, numbered jobs on a Kanban board, offers with purchase price and markup, time reporting against quoted hours, files and mail copies, status reports, ÄTA and claims. Success is that the team runs every job from enquiry to invoice in one place and sees early when time or delivery slips.

## Positioning

Built for one small Swedish studio working in tailoring, carpentry, graphic design and web development, around its own job numbering (`kundnr-ÅÅMM-löp`), its Nextcloud folder tree and its budget-warning rules. Not a generic ERP.

## Operating Context

Daily use, often several times a day. Office work at wide screens with dense data (board, offer rows). Site work on phones, sometimes outdoors. Files live in Nextcloud and are browsed there too. Offers and status reports leave the app as PDFs for customers.

## Capabilities and Constraints

- UI in Swedish, code in English.
- Avalonia 12 with compiled bindings, CommunityToolkit.Mvvm, desktop and browser (WASM). WASM must stay trim-safe: source-generated JSON, explicit `ViewLocator`, trim analyzer on.
- Budget warning: yellow at 80 %, red at 100 % of quoted hours.

## Brand Commitments

None yet. M29 has no supplied colours, typeface or logo; the PDF logo is a placeholder. Use a neutral wordmark and keep colours easy to swap later. Never invent a brand logo.

## Evidence on Hand

Seeded Swedish test data (`tools/M29.DevSeed`). No real customer content or brand assets.

## Product Principles

- The board is home: status, delays and budget must read at a glance.
- Same task, any screen: what a maker does in the workshop or at a customer works on a phone.
- Money and margins are Admin-only, in the UI and the API.
- Calm and familiar beats clever: staff use it all day.

## Accessibility & Inclusion

WCAG 2.2 AA: 4.5:1 text contrast in light and dark, visible keyboard focus, status never shown by colour alone, targets at least 24 px, screen-reader names on every control.
