---
name: add-ui-text
description: Adds or changes user-visible text in Faiza Cash so the Russian/Tajik localisation tests keep passing - frontend t() strings, server error messages and PDF/CSV report texts. Use whenever a page, dialog, error message or report label is added or reworded.
---

# Adding interface and report text

Russian is the source language and the dictionary key. Tajik translations need proofreading by a native speaker, so mark new ones as such in your report.

**Frontend (`frontend/src`).**
1. Wrap every Russian string in `t('...')` from `../i18n/index.js`. Interpolate values outside the call: `{t('Касса №')} {id}`, not inside the string. `frontend/tests/i18n.test.js` fails on any unwrapped Cyrillic and on any `t()` key without a translation.
2. Add the Tajik entry to `frontend/src/i18n/tg-finance.js` (finance features) or `frontend/src/i18n/tg.js`. Keys must match exactly, including punctuation and trailing spaces.
3. Run `npm --prefix frontend test`.

**Server error messages.** Endpoints return Russian text in `BusinessException` or `Results.Problem`. The frontend shows `t(detail)`, so a message needs a Tajik entry in the frontend dictionary to appear translated; without one it stays Russian.

**PDF, CSV and audit texts (`backend/src`).**
1. Use `T("...")` from `FaizaDistribution.Application.Texts` and add the pair to the dictionary in `Application/Services/Texts.cs`. Format strings use `{0}` placeholders: `T("Касса №{0}", id)`.
2. `TextsTests` scans `PdfReport.cs`, `ReportEndpoints.cs`, `RepresentativeReportEndpoints.cs` and `ShiftReportEndpoints.cs`; add a new report file to its list.
3. Audit action names live in `AuditEndpoints.Actions` (Russian); the frontend translates them with `t()`.
4. Run `dotnet test backend/tests/FaizaDistribution.UnitTests`.
