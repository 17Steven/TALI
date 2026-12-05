# Native filter and navigation refinement

## Scope
Existing TALI MAUI blue/white Operate surface, not a rebrand. Release candidate version1.8/code10. No SQL migration or remote-data change.

## Design
- Search remains visible and explicit: keyboard Search or Buscar applies the persistent draft.
- Filtros discloses advanced choices; Estado/Categoría/Proveedor/Rol/Tipo de venta and Desde/Hasta have persistent labels independent of native picker values.
- Draft edits never refresh/rebuild controls while typing. Ocultar filtros retains pending edits; Aplicar filtros validates/commits and resets page1. Restablecer clears both draft and applied state. Applied summary and Cambios sin aplicar distinguish the two.
- Filter before20-record slicing, stable caller ordering, isolated module/payment-history states, full business totals unchanged. Count and lightweight previous/page/next controls; no pager on a single page.
- Existing bottom destinations retained, Por pagar remains second with full accessible name. Auto-sized row/columns, whole-word labels, constant2dp stroke and bold text in both states remove selection-dependent measurements. Reveal only the measured selected item, preserving existing scroll when fully visible.
- User temporarily hides the global + overlay at its owner with IsVisible=false and InputTransparent=true. Refresh/open/close replace only children and cannot restore visibility. Reusable shortcut code remains; client, movement, quotation and order creation remain available in their modules. No global handler/auth/theme modifications.

## Coverage
Products/reference catalog, clients, quotations, orders, financial movements, web requests, accounts payable, suppliers, users; supplier-payment and order-payment histories. Dashboard/configuration remain unpaged with full-history links.

## Verification boundaries
Pure state/paging/date/draft/navigation-offset behavior and source integration are automated. Android build and signing do not establish physical-device acceptance. qa/NativeUiReview links actual current views into a separate unshipped com.tali.uireview host, using only synthetic records and fake offline auth/sync. Its manifest requests no network permission. Fresh workspace AVD uses an already installed Android36 image, radio/Wi-Fi restricted; no existing AVD or customer's app/data is reset. Native host bypass is not present in the commercial application.

## Final scoped verification
The global+ obstruction is resolved by the user-approved visibility-only correction.174 offline checks,42 current source/resource hashes with zero drift, and five actual native lifecycle checks pass. At360dp/font130%, the AP Filtros action is unobstructed and its tap opens the panel; selected Por pagar remains wholly within its outline. Resolved native captures, signing and artifact identity are recorded in artifacts/native-refinement-source-manifest.json and artifacts/native-ui-review/verification.md. Physical-device and production/cloud acceptance remain unverified.
