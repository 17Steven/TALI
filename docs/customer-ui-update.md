# Customer-facing mobile update 1.7

## Scope

No database migration is required. This update preserves the existing connection,
accounts-payable and delete/cancel protocols. Do not rerun migrations for these UI changes.
Install the APK over the existing app without uninstalling or clearing data; back up first.

## List coverage

All lists use explicit Search / Apply and Clear filters, 20 records per page,
result counts, previous/next controls, deterministic ordering and independent state.
Filtering occurs before slicing. Dates include both selected calendar days.

| Record module | Filters | Ordering |
| --- | --- | --- |
| Products / reference catalog | Name, number, category, active state | Name, ID |
| Clients | Name, number, contact, notes, registration dates | Name, ID |
| Quotations | Number, client, products, notes, state, sale type, document dates | Recent date, ID |
| Orders | Number, client, products, state, sale type, creation dates | Recent date, ID |
| Web requests | Number, client, contact, product, notes, state, request dates | Recent date, ID |
| Financial movements | Number, description, category, linked record, type/state, dates | Recent date, ID |
| Accounts payable | Number, supplier, reference, concept, notes, state, supplier, due dates | Recent document date, ID |
| Suppliers | Name, number, contact, notes, active state | Name, ID |
| Users (read-only) | Name, number, email, role | Name, ID |
| Supplier payment history | Number, description, state, payment dates | Recent date, ID |
| Order payment history | Number, description, category, state, payment dates | Recent date, ID |

Dashboard summaries remain bounded previews with links to full lists. Financial and
payable summary totals remain full-business totals, explicitly labeled, not page totals.
Configuration forms and bounded summary charts are not paginated.

## Customer presentation

The bottom bar includes **Por pagar** in the initially visible group, with the full
accessible name **Cuentas por pagar**. A horizontal scroll cue preserves readable
touch targets and every existing destination on narrow phones.

Developer connection/setup panels and database/storage diagnostics are removed
from the customer surface. Account session, pending updates, backup, recovery and
sign-out remain available. Raw exceptions and service diagnostics do not reach dialogs;
known payment conflicts retain a safe actionable explanation without server details.
Mapping is selected by source, not by text keywords: authored dialogs preserve complete
business names, quotation notes, reference links and confirmation consequences. Only
exception/backend-result sources enter diagnostic mapping before reaching a dialog.

## Verification boundaries

The regression harness exercises paging/filter behavior and customer error mapping
alongside the existing isolated native SQLite deletion/payable tests. Source assertions
prove screen integration and complement behavioral tests; they are not native UI proof.
Build and APK signing/identity verification do not establish physical-device usability.

Before wide rollout, check the bottom navigation, search keyboard, filters, date ranges,
last-page deletion, both payment histories and backup sharing on a narrow Android phone.
No live production records or devices were modified during implementation.
