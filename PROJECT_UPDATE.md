# Khan Baba POS — Windows Native WPF Migration Roadmap

> **Migration scope:** Replace the **Windows Desktop client only** with a native C#/.NET WPF application. Android remains Flutter and continues to use the existing SQLite database format and approved sync workflows.
> **Strict UI framework rule:** Use **WPF (Windows Presentation Foundation)** only. **Do not use WinUI 3, Windows App SDK, MAUI, a web wrapper, or Flutter Windows.**
> **Windows platform retirement:** Flutter Windows runner and its GitHub build/release workflow are being removed. Android Flutter remains the supported Flutter client; all future Windows UI, hardware, sync, and release work belongs in `desktop-wpf/`.
> **Repository:** https://github.com/magscacoffice/general_store_pos
> **Branch status (2026-12-02):** PR #5, PR #8 and the follow-up test/documentation PR #9 are merged into `main` (PR #9 merge commit `4105fd30587acac30b712817bb1dd513851250ab`). The owner removed all older development branches before this work. One temporary branch, `codex/complete-pending-pos-code`, remains after merge; the available GitHub connection cannot delete branch refs, so it still needs manual deletion from the repository Branches page.
> **Current status (2026-12-02):** Main contains the native WPF client, Android-to-Windows manual schema-v18 backup restore, restored Wholesale customer support, and the Windows PrintDialog/driver receipt path with RAW ESC/POS as an alternate. Main's post-PR #8 WPF Release/package workflow and Android no-artifact validation both passed. The current follow-up adds real schema-v18 retry integration tests for missing supplier/customer dependencies and missing expense/reminder stable IDs; WPF Release build and 117/117 tests passed on Actions run #17 (https://github.com/magscacoffice/general_store_pos/actions/runs/46774096990). Android source was not changed. Real Google OAuth/Drive two-device round-trip, physical SpeedX SP60D / Black Copper BC-86AC output, scanner hardware, PDF/backup on a store PC, display/DPI and full Flutter/WPF parity remain owner-side acceptance gates. Production updater installation remains blocked until the owner provides the production code-signing certificate and trusted publisher thumbprint.

## Immediate owner priority — Windows cashier-first operation (2026-11-16)

Owner wants Windows WPF to remain usable for daily billing while other Windows modules are completed incrementally later. Android Flutter must remain untouched.

- [x] Keep the Windows New Sale workspace as the cashier landing screen, scanner-focused after startup and after adding each product.
- [x] Preserve repeated barcode behaviour: add the next unit to the existing cart line, bounded by available stock.
- [x] Preserve draft/pending bill autosave in the existing SQLite v18 `pending_bills` table; starting another bill first saves the active draft. Completed checkout is posted transactionally to the existing `sales`, `sale_items`, stock and Khata tables by `SalePostingService`.
- [x] Add visible Print Bill action in the New Sale workspace; persist the current draft before opening the print preview. Draft printing is read-only and must not deduct stock or post a sale.
- [x] Add cashier keyboard shortcuts at the window level: F2 scanner, F4 customer, F5 new bill, F6 discount, F7 received amount, F8 payment mode, F9 print/preview, F10 complete sale; Ctrl+P also opens print/preview.
- [x] Cashier actions are separated: **F9 = Save & Print**, **F10 = Save Only**, and **Draft Preview** is read-only. Printer & Invoice retains F9/Ctrl+P thermal print shortcuts. Physical printer output still requires a Windows PC and BC-86AC acceptance test.
- [x] Add a non-blocking startup update check and an in-app update-available indicator; offline or failed update checks must never block New Sale or local billing.
- [ ] **Signed updater release gate:** `NativeUpdateService` checks the latest GitHub Release and validates the release manifest, SHA-256 and Authenticode publisher. Download/install remains intentionally disabled until the owner provides the production code-signing certificate and its trusted thumbprint is pinned. Do not install unsigned or untrusted packages.
- [ ] Publish a versioned Windows installer and `khan-baba-release.json` manifest as GitHub Release assets after Windows runtime tests, code signing, checksum generation and installer/data-preservation tests pass. Only then can the app notify, download and install future feature updates safely.
- [ ] Verify F2/F4/F5/F6/F7/F8/F9/F10 and Ctrl+P on a real Windows cashier PC; verify barcode scanner focus and the saved default printer with the physical SpeedX SP60D and Black Copper BC-86AC.
- [ ] Confirm startup update notification against a real published test release; confirm offline startup does not delay billing.
- [x] Windows Release build, WPF regression tests, self-contained win-x64 publish and artifact upload passed on GitHub Actions run #390 (2026-11-16). Artifact: `KhanBabaPOS-Windows-x64-390` (artifact ID `14222191243`, expires 2026-12-16); run: https://github.com/magscacoffice/general_store_pos/actions/runs/43857899968. This is an unsigned test artifact, not a signed production installer. Do not merge Draft PR #5 or declare production-ready until the independent migration, sync, auth, printer and owner acceptance gates are passed.

## 1. Non-negotiable compatibility rules

- [x] Keep Android's Flutter implementation, Android validation workflow, and existing mobile user experience intact; Android analyzer and test validation passed after the test harness fix.
- [x] Separate native Windows WPF application exists under `desktop-wpf/`; Release build and 93 WPF tests pass. Android Flutter and shared SQLite remain separate. Full target-PC acceptance and final cutover remain pending.
- [ ] Preserve business behaviour: sale posting, stock movements, purchase posting, returns, discounts (including percentage discounts), received amounts, customer balances/Khata ledger, profit calculations, invoice totals, and all existing validation rules.
- [x] Preserve Walk-in / Retail and Khata customer types, and restore **Wholesale Customer** in both Android Flutter and Windows WPF. Legacy records and wholesalePrice columns remain compatible; wholesale rate fallback/cost-floor, discounts, payment methods and balances are covered by regression tests.
- [x] No SQLite schema version, table/column names, IDs, database path, sync identifiers, tombstone semantics or backup format were changed by this follow-up.
- [x] Windows remains local-first and uses the existing Windows-master Google Drive snapshot workflow. No Firebase/Firestore business-data sync was added to Windows.
- [x] Ordinary sales, inventory, purchases, returns, printing, reports and local access remain local; network is used only for approved Drive sync and update checks.
- [x] WPF uses the existing `%LOCALAPPDATA%\\KhanBabaPOS\\Data\\khan_baba_pos.db` path and `.active_database` restore pointer; installer/update must not replace the live database.
- [x] WPF schema verification, staged restore, integrity/hash validation and verified backup-before-import safeguards are implemented and covered by tests.
- [ ] No production feature is marked complete until it is implemented, built, tested against a copy of the real schema, and its parity with Flutter is verified.

## 2. Deep audit — repository inventory

The Android client remains Flutter/Dart. The native `desktop-wpf/` Windows client and `desktop-wpf.Tests/` were merged through PR #5; the current follow-up branch carries additional changes pending review. The Flutter Windows runner and Windows-specific build/release workflow have been retired. Current GitHub Actions validate Android source/tests, POS sync/invoice tests and native WPF build/schema/transaction tests without publishing release artifacts.

### 2.1 Flutter screens and current WPF implementation / remaining targets

| Existing Flutter file / feature | WPF implementation or remaining target | Responsibilities to preserve |
|---|---|---|
| `main.dart`, `auth_gate.dart`, `login_screen.dart` | `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`; Login/access/role parity remains pending | Startup shell exists; implement approved local/offline access and role checks without introducing Firebase business sync |
| `dashboard_screen.dart` | `MainWindow.xaml`, `MainWindow.xaml.cs` | Initial native navigation shell and dashboard-hosted cashier workspace exist; full role-aware navigation/status parity remains pending |
| `sales_screen.dart` | `MainWindow.xaml`, `MainWindow.xaml.cs`, `Services/SalePostingService.cs` | Native cashier source, pending bills, Walk-in/Khata/Wholesale, discounts, price edits and transactional posting implemented; broader parity acceptance remains pending |
| `inventory_screen.dart` | `InventoryWindow.cs`, `Services/InventoryService.cs` | Product CRUD/search, barcode uniqueness, retail/wholesale rates, stock, damaged quantity, active status and stock unit source implemented |
| `scanner_screen.dart` | `MainWindow.xaml.cs` keyboard-wedge scanner input; dedicated `ScannerWindow` remains pending | Barcode keyboard input and search are implemented; camera/serial scanner adapter and physical SpeedX SP60D testing remain pending |
| `purchase_screen.dart` | `PurchasesWindow.cs`, `Services/PurchaseService.cs` | Searchable purchase/stock entry source implemented; invoice/ledger/stock integration tests remain pending |
| `supplier_invoice_capture_screen.dart` | `Views/SupplierInvoiceReviewWindow.xaml` (Windows scope gated) | Existing invoice review/conversion/posting rules; mobile camera/ML Kit capture stays Android-only unless a separately approved Windows document-input design is added |
| `party_screen.dart` | `PartiesWindow.cs`, `Services/PartyService.cs` | Customer/supplier list, creation, Khata/Wholesale account classification and reclassification source implemented |
| `customer_khata_screen.dart` | `KhataWindow.cs`, `Services/KhataService.cs` | Customer balance/ledger/receipt source implemented; broader parity tests remain pending |
| `customer_history_screen.dart` | `CustomerLedgerWindow` in `KhataWindow.cs` | Full ledger copy/print-to-PDF and selected-period item statement (sales and returns) source implemented; target Windows PDF/print acceptance pending |
| `history_screen.dart` | `SalesHistoryWindow.cs` | Sales history search and invoice detail source implemented; full reprint/return navigation acceptance remains pending |
| `sales_report_screen.dart` | `SalesReportsWindow.cs`, `Services/SalesReportService.cs` | Date filters and report summary source implemented; report parity tests remain pending |
| `profit_loss_screen.dart` | `ProfitLossWindow.cs`, `Services/ProfitLossService.cs` | Existing income/cost/expense and profit calculation source implemented; parity test remains pending |
| `expense_screen.dart` | `ExpensesWindow.cs`, `Services/ExpenseService.cs` | Expense create/list and totals source implemented |
| `sale_return_screen.dart` | `SaleReturnWindow.cs`, `Services/SaleReturnService.cs` | Return/refund transaction source implemented; disposable-database integration tests remain pending |
| `return_history_screen.dart` | `Views/ReturnHistoryWindow.xaml` | Return list, details and audit trail |
| `reminders_screen.dart` | `RemindersWindow.cs`, `Services/ReminderService.cs` | Reminder create/list/complete source implemented |
| `salesmen_management_screen.dart` | `StaffManagementWindow.cs`, `Services/AccessService.cs` | Native staff/access source and role-gated mutation guards implemented; real cashier role/permissions acceptance remains pending |
| `printer_screen.dart` | `PrinterInvoiceWindow.cs`, `Services/PrinterSettingsService.cs` | Printer queue selection/persistence, 80mm ESC/POS test/receipt source, invoice preview and PDF save/open implemented; physical BC-86AC acceptance pending |
| `backup_screen.dart` | `BackupRestoreWindow.cs`, `Services/DatabaseBackupService.cs` | Verified backup and staged restore with SHA-256, schema validation and atomic active-pointer switch implemented and tested |
| `cloud_sync_screen.dart` | WPF Cloud Sync window/service — implemented in source | Native Drive connection/sync window, pending-conflict comparison and Keep Windows / Use Other Device actions added; target-PC Google OAuth and offline acceptance remain pending |
| `drive_sync_service.dart` | WPF Drive snapshot service — enabled in source | OAuth/DPAPI token storage, Drive v3 upload/download, stable device identity, schema-v2 hash validation, pre-merge backups, Windows-master manifest, transactional merge, 2-minute retry scheduler and conflict UI added; real-account/runtime acceptance remains pending |
| `update_manager.dart`, `windows/windows_update_service.dart` | `Services/NativeUpdateService.cs` | GitHub Release detection, signed manifest/SHA-256/Authenticode validation and staged installer launch; production signing certificate remains a hard gate |
| `windows/system_tray_service.dart`, `windows/pos_windows.dart` | `Services/SystemTrayService.cs`, `Services/WindowCoordinator.cs` | Tray menu, dashboard and cashier window lifecycle, multiple pending bills, minimize/restore and close handling |
| `windows/desktop_theme.dart`, `windows/desktop_app_bar.dart` | `Themes/Colors.xaml`, `Themes/Controls.xaml`, `Styles/DataGrid.xaml` | Consistent desktop typography, controls, focus/hover states, scrolling and shared visual language |

### 2.2 Shared logic and supporting modules

- `db_helper.dart` (145 KB) is the central source of truth for SQLite schema, version-18 creation/upgrades, CRUD, atomic sale/purchase/return operations, customer balances, Khata transactions, reporting queries, pending bills and sync queue.
- `invoice_unit_converter.dart` defines canonical units, suggested conversions, integer stock quantity conversion and base-unit cost calculations. Port these rules with parity tests.
- `drive_sync_service.dart` and the Drive snapshot/conflict methods in `db_helper.dart` define a non-trivial two-way sync contract; port the contract rather than designing a new sync format.
- `gemini_invoice_ocr_service.dart` and the camera/ML Kit parts of `supplier_invoice_capture_screen.dart` are currently Android-oriented. They are not a reason to add an online OCR dependency to Windows. Windows OCR is out of initial scope unless explicitly approved.
- `update_manager.dart` contains Android update behaviour; `windows_update_service.dart` is the Windows-specific update reference. Preserve platform-specific install/update paths.
- `functions/index.js`, Firebase configuration and messaging are not to be repurposed as Windows business-data sync.

### 2.3 Existing automated tests to port or reproduce

- `test/invoice_unit_converter_test.dart`: unit conversion and base-unit cost.
- `test/supplier_invoice_conversion_test.dart`: SQLite purchase invoice posting, pack conversion, stock and supplier totals.
- `test/drive_sync_integration_test.dart`: snapshot import, sync conflict detection and conflict resolution.
- `test/widget_test.dart`: inspect for current startup/widget assumptions; WPF will have its own view-model/service tests and Windows UI smoke tests.
- GitHub Actions retain Android APK and POS sync/invoice tests and include a separate native WPF Windows build workflow. Do not restore a Flutter Windows build/package workflow.

## 3. Existing SQLite architecture — compatibility contract

### 3.1 Database file and version

- Current SQLite schema version: **18** (defined in `DBHelper.initDB()`).
- Windows data directory: `%LOCALAPPDATA%\\KhanBabaPOS\\Data` (with existing APPDATA/profile fallbacks if LOCALAPPDATA is not writable).
- Default database: `khan_baba_pos.db`.
- Restore activation: `.active_database` may point to a staged `khan_baba_pos_*.db` file. The WPF client must resolve and validate this pointer exactly and must not delete an open/live database.
- Flutter `sqflite_common_ffi` is used for desktop SQLite access. WPF will use Microsoft.Data.Sqlite through EF Core SQLite while retaining the exact existing database file and SQL schema.

### 3.2 Tables and key fields found in schema v18

| Table | Important columns / role |
|---|---|
| `products` | `id`, `name`, unique `barcode`, `price`, `purchasePrice`, `wholesalePrice` (persisted default wholesale unit rate; use as the default editable item rate for Wholesale customers when available), `damaged_quantity`, `quantity`, `is_active`, `stock_unit` |
| `sales` | `id`, `total_amount`, `discount`, `final_amount`, `payment_type`, `customer_id`, `salesman_uid`, `salesman_name`, `customer_type`, `received_amount`, `balance_due`, `sync_id`, `customer_sync_id`, `date` |
| `sale_items` | `id`, `sale_id`, `product_id`, `barcode`, `product_name`, `quantity`, `sale_price`, `purchase_price`, `line_total`, `cost_total`, `sync_id`, `sale_sync_id`, `stock_unit` |
| `parties` | `id`, `name`, `phone`, `type`, `customer_type`, `sync_id`, `balance` |
| `purchases` | Product/supplier references, quantity/cost/total/date, invoice group/number/date, invoice total/discount/tax/paid/balance, image path, invoice unit label/quantity, conversion factor, base unit and invoice-unit cost |
| `expenses` | `id`, `title`, `amount`, `date`, `sync_id` |
| `reminders` | `id`, `title`, `details`, `date`, `is_done`, `sync_id` |
| `khata_transactions` | `id`, `party_id`, `type`, `amount`, `note`, `date`, `sync_id`, `party_sync_id` |
| `sale_returns` | `id`, `sale_id`, `customer_id`, `reason`, `refund_method`, `refund_amount`, `date`, sync IDs |
| `sale_return_items` | Return/sale item/product references, barcode/name, quantity, sale/purchase price, line/cost totals, condition, sync IDs and stock unit |
| `sync_queue` | Collection/document key, operation, payload, created time, attempts and last error; unique collection/document pair |
| `khata_reminder_log` | Party + oldest due date + creation time; unique pair |
| `pending_bills` | `bill_id` primary key, label, serialized payload, updated time |
| `drive_sync_conflicts` | Source device, snapshot hash, entity type/key, local/remote payload, status, resolution and timestamps |
| `drive_sync_aliases` | Source device + remote sync ID mapped to local sync ID |
| `drive_sync_tombstones` | Deleted entity type/key/time/source device; unique entity pair |
| `drive_sync_ignored_tombstones` | Source device + entity type/key composite primary key |

**Important:** The table above is an inventory, not a substitute for the complete DDL. Before implementing EF Core entities, extract every column, nullability, default, unique constraint, index and migration step from the full version-18 DDL and `onUpgrade` path. Use explicit `ToTable`, `HasColumnName`, `HasColumnType`, key, index and default mappings. Do not let EF Core convention-based migrations rename or recreate the legacy tables.

### 3.3 Proposed data access design

- [x] Target framework: `net10.0-windows` WPF; confirmed the Windows GitHub Actions runner restores and builds this target successfully.
- [ ] EF Core SQLite for entity mapping/query composition, plus explicit parameterized SQL for operations whose exact transaction semantics must match the Flutter implementation.
- [ ] Map the existing tables in-place; do not create a second business database or a new schema namespace.
- [ ] Preserve SQLite integer primary keys, nullable foreign keys, REAL money fields, TEXT date representation, sync IDs and exact legacy column casing.
- [ ] Use `decimal` in C# domain calculations where appropriate, but serialize/write values to SQLite in a way that matches the existing Flutter double/REAL behaviour; prove rounding/formatting parity with golden tests before changing any persisted calculation.
- [x] Native WPF sale, purchase and return transaction services use SQLite transactions for linked stock/accounting updates; automated transaction tests pass.
- [x] Add a read-only database compatibility gate: inspect `PRAGMA user_version`, `sqlite_master`, table columns, primary keys, required defaults/NOT NULL constraints and indexes before opening the database for normal operations.
- [x] Keep the shared SQLite schema at version 18 for the current migration and sync follow-up; do not bump it unless a separately reviewed migration is required.

## Follow-up hardening — Windows Drive disconnect concurrency (2026-11-22)

- [x] Fixed a race in Windows Google Drive disconnect: stop the periodic timer, wait for any in-progress sync/merge to finish, create and verify the local safety backup, and only then revoke/delete OAuth credentials.
- [x] If backup creation/verification or disconnect is cancelled/fails while credentials remain, restart auto-sync rather than leaving a connected account silently paused.
- [ ] Run the WPF Release build and full test suite for this follow-up commit. Earlier validation (93/93 WPF tests and 0 build warnings/errors) applies to the preceding source revision, not this concurrency fix.
- [ ] Real Windows laptop and two-Gmail cross-device acceptance remains owner-side; no APK, ZIP, installer or release artifact is authorized.

## Follow-up hardening — WAL-safe restore rollback snapshot (2026-11-22)

- [x] Shared Android/Windows Backup & Restore screen now creates the pre-restore safety copy through SQLite `VACUUM INTO` while the live database connection is still open, so committed WAL transactions are included.
- [x] Opens the new safety snapshot read-only and requires `PRAGMA integrity_check = ok` before closing the live database or switching the active database pointer.
- [x] Removed the raw live `.db` file copy from this restore safety path; a failed snapshot/integrity check cancels restore before changing the active database.
- [ ] Re-run Android tests on Android/Linux and Windows runners, plus WPF Release build/tests, against the updated source. Earlier test counts apply to their recorded revisions only.
- [ ] Verify restore with a deliberately WAL-pending write and then test rollback/reopen on physical Android and Windows devices. No build artifacts generated.

## Follow-up hardening — deferred sync records are not marked processed (2026-11-22)

- [x] Windows-master merge now distinguishes intentional skips (for example, a tombstone/re-add conflict retained for Windows review) from records deferred because a required stable ID or parent record is missing.
- [x] A device snapshot is marked fully accepted only when it has **zero pending conflicts and zero deferred records**. This prevents missing-parent sales, sale items, purchases, Khata transactions, returns or return items from being silently abandoned as an already-processed snapshot.
- [x] Added focused WPF unit tests for the snapshot acceptance rule: fully complete snapshots are accepted; any pending conflict or deferred record keeps the snapshot pending.
- [ ] Run WPF Release build and all tests after these sync changes. Previous 93/93 result is from an earlier revision and is not evidence for this new code.
- [ ] Validate on real Android + Windows devices with out-of-order parent/child records, repeated polling, duplicate delivery and conflict resolution. No APK, ZIP, installer or other build artifact generated.

## Follow-up hardening — sync lifecycle serialization (2026-11-22)

- [x] Windows conflict resolution now uses the same sync gate as snapshot import/export and disconnect. A user-approved conflict choice can no longer race with a simultaneous sync merge and be overwritten by that merge.
- [x] Android Drive disconnect now blocks new sync attempts, waits for an in-flight connection/migration and active sync to finish, then creates and verifies the safety snapshot before deleting credentials.
- [x] If Android safety backup creation fails, credentials remain in place and auto-sync can resume after the disconnect gate is released.
- [x] Windows merge now defers sale items when either their parent sale or referenced product is missing, keeping the snapshot unaccepted for a later retry.
- [ ] Run current WPF Release build and unit tests after these changes; earlier workflow runs do not validate this latest revision.
- [ ] Run Flutter analyze/tests and physical Android + Windows paired-device scenarios, including connect/disconnect during active sync, repeated polling, out-of-order parent/child delivery and simultaneous conflict resolution.
- [ ] Confirm real-device retries complete deferred records and that duplicate deliveries remain idempotent. No APK, ZIP, installer or other build artifact generated.

## Validation results — sync lifecycle hardening (2026-11-22)

- [x] Windows WPF Release build passed with 0 warnings and 0 errors on commit c778aaf26c6f125fd488a717f69eb58468432bad.
- [x] WPF unit tests passed: 97 passed, 0 failed, 0 skipped on the same commit.
- [x] Flutter analyze passed for the changed sync/invoice files on commit 1e42e9150f71004b10a4f94f9d3fc6aa4f85be85.
- [x] Flutter tests passed on both Ubuntu and Windows: 22 passed on each runner, including the Android/Windows Drive reconciliation integration test.
- [ ] Physical-device validation is still required for actual Google OAuth, simultaneous Android/Windows network timing, disconnect during a real upload, and deferred-record retries against live Drive data.
- [ ] No APK, Windows ZIP, installer or other build artifact was generated. Changes remain on feature/complete-project-pendings; main was not merged.

## Repository-wide review — 2026-11-22 (PROJECT_UPDATE.md rules applied)

**Review branch:** `feature/complete-project-pendings`  
**Review baseline:** `4d2132f7e71c6c6cacc47387fc21c86f6c848287`  
**Scope inspected:** all 221 tracked paths from the recursive repository tree; Android Flutter screens/data/sync/backup, native WPF app/services, schema-v18 verifier and fixtures, Firebase rules/function, installer and GitHub Actions. This was a source review of the branch, not a live-database or physical-device test.

### Reconciled older findings

- [x] Android manual backup now creates a SQLite `VACUUM INTO` snapshot and validates integrity/required tables before export; restore rollback snapshot is created while the live connection is open and verified before the active DB pointer changes.
- [x] Android and WPF Drive connections now enforce a verified Gmail binding per local app data profile; disconnect does not clear the binding. Separate businesses still require isolated app data/database profiles and separate Gmail accounts.
- [x] Wholesale customer selection and the Wholesale-only product-rate editor have been removed from both clients; legacy database fields and old records remain for compatibility.
- [x] Latest recorded CI validation is WPF Release build 0 warnings/0 errors and 97/97 tests, plus Flutter analyze and 22/22 tests on both Ubuntu and Windows. No package artifact was produced.
- [ ] Physical Android/Windows paired-device, Google OAuth, printer, scanner, PDF, display/DPI and backup/restore acceptance remains owner-side.

### New source-level finding — Drive import dependency accounting

- [x] **Resolved:** WPF Drive merge defers purchases with unresolved non-empty `supplier_sync_id` and sale returns with unresolved non-empty `party_sync_id`; the snapshot remains pending until the parent exists. Schema-v18 retry integration tests now cover both paths (117/117 WPF tests passed; run #17).
- [x] **Resolved:** Expenses/reminders without stable `sync_id` are counted as deferred; the schema-v18 integration test proves they import once after stable IDs arrive.
- [x] Added focused schema-v18 disposable-database integration tests for purchase/supplier, sale/return/customer and expense/reminder stable-ID retry paths, including duplicate delivery.
- [x] WPF Release build passed with 0 warnings/errors and 117/117 tests passed on Actions run #17: https://github.com/magscacoffice/general_store_pos/actions/runs/46774096990. No APK, ZIP, installer or release artifact was produced by that test run.

### Additional review observations

- [x] WPF uses installed-app OAuth loopback + PKCE, stores tokens using current-user DPAPI, and has a client-specific token cache. Historical notes requiring `GOOGLE_WINDOWS_CLIENT_SECRET` apply to the retired Flutter Windows implementation and are superseded by the native WPF OAuth implementation.
- [x] Windows Drive sync is currently enabled by the explicit owner-approved source flag; import is enabled and guarded by envelope/hash/schema validation plus a verified pre-merge backup. Historical notes saying Drive imports remain disabled are superseded by the later owner approval and implementation entries.
- [x] Windows restore stages a new database and atomically changes `.active_database`; Android restore similarly uses a staged file and pointer rollback. Existing live DB files are not overwritten in place.
- [ ] Production updater/installer remains blocked on the owner's code-signing certificate and pinned publisher thumbprint. The installer workflow is manual-only and can compile/upload an unsigned test installer only when explicitly dispatched; do not dispatch it without separate authorization.
- [ ] Full real-device cross-platform round-trip, account isolation, out-of-order record retry, duplicate delivery, revoked consent/offline recovery, hardware and owner sign-off remain open.
- [ ] Continue to follow the PassBook CLAUDE.md rules: document requirements first, surgical changes only, reproduce defects with tests, and report only validation actually run.

**Artifact rule:** This review and follow-up work do not authorize any APK, Windows ZIP, installer, release or other build artifact. Keep work on `feature/complete-project-pendings`; do not merge to `main`.

## Repository review follow-up — Drive record lifecycle and sale recall (2026-11-22)

### Fixed in source; validation in progress

- [x] WPF Drive merge now defers a purchase when its non-empty `supplier_sync_id` cannot be resolved locally. It no longer imports that purchase with a silently missing supplier link.
- [x] WPF Drive merge now defers a sale return when its non-empty `party_sync_id` cannot be resolved locally.
- [x] WPF Drive merge now increments the deferred-record count when an expense or reminder has no stable `sync_id`; the snapshot therefore cannot be marked fully accepted after silently skipping that row.
- [x] Added focused unit tests for required-party-reference and missing-stable-ID predicates in `DriveSnapshotMergeAcceptanceTests.cs`.
- [x] GitHub Actions run #471 passed on commit `474a5a79a5d5148f05b2e01d64b158df9198798d`: WPF Release build 0 warnings/0 errors; 105 tests passed, 0 failed, 0 skipped. Run: https://github.com/magscacoffice/general_store_pos/actions/runs/45008110801.
- [x] Disposable schema-v18 merge retry integration tests have been added. Live Google Drive upload/download and paired-device acceptance remain separate owner-side checks.

### Recalled-sale revision protocol — implemented; automated validation in progress

- [x] Android and Windows recalled-sale edit paths now create monotonic per-sale revision markers in the existing `drive_sync_tombstones` table. Revision keys use `sale_sync_id|revision`; no base schema version change is required.
- [x] Both edit paths emit sale-scoped deletion markers for replaced `sale_items` and sale-generated `khata_transactions`. Keys use `sale_sync_id|record_sync_id`, so an old marker cannot delete another bill's records.
- [x] Android snapshot export already includes the tombstone collection; Windows snapshot export includes the same table. Replacement sale-generated Khata rows are linked to their bill by `sale_ledger` tombstone keys (`sale_sync_id|ledger_sync_id`); no new snapshot fields or SQLite columns are introduced. The Windows master importer applies only an accepted sale revision, reconciles stock and due-balance deltas, replaces sale items, and applies linked ledger deletions.
- [x] Windows-master snapshots now reconcile existing sales on Android. Android replaces sale details and item rows only when applying the authoritative master snapshot; local sales with returns or changed customer links are protected.
- [x] Windows keeps a per-sale revision high-water mark. Older snapshots cannot roll a sale back or reintroduce replaced sale items/ledger entries. Ledger rows from a stale or rejected sale revision are not imported. Same-revision divergent edits create a conflict that follows the Windows-master keep-local policy.
- [x] Added WPF and Flutter integration coverage for recalled-sale edit, item replacement, stock delta, Khata balance delta, ledger deletion, repeated snapshot delivery, stale snapshot replay, and same-revision concurrent edits. Latest Flutter run #134 passed 23/23 tests on Ubuntu and Windows; latest WPF run #492 passed 106/106 tests.
- [ ] Physical Android/Windows paired-device testing is still required for online/offline edits, real Drive upload/download, and a return created between snapshots.
- [ ] Test the complete business cases with quantity increases/decreases, product substitutions, discounts, cash/partial/credit, later receipts, returns, rollback, duplicate deliveries and simultaneous edits on actual disposable databases/devices.
- [ ] Until physical-device acceptance and the remaining business-case matrix pass, Drive sync remains a development/acceptance feature rather than production-accepted accounting synchronization. The owner-approved source flag remains unchanged.

## Validation update — Drive dependency deferral fix (2026-11-22)

- [x] WPF Release build succeeded with 0 warnings and 0 errors.
- [x] WPF test suite passed: 105 passed, 0 failed, 0 skipped.
- [x] GitHub Actions run #471 validated commit `474a5a79a5d5148f05b2e01d64b158df9198798d`: https://github.com/magscacoffice/general_store_pos/actions/runs/45008110801
- [x] Local schema-v18 retry integration tests now cover unresolved supplier/customer references and missing stable IDs. Real Drive API/account round-trip remains pending.
- [x] Recalled-sale revision/tombstone protocol is implemented and covered by WPF/Flutter integration tests; live multi-device acceptance remains pending.

## Recalled-sale revision protocol — implementation and validation (2026-11-22)

- [x] No SQLite schema-version bump was required; the protocol uses the existing `drive_sync_tombstones` table and keeps schema-v18 compatibility.
- [x] Windows WPF Release build succeeded with 0 warnings and 0 errors on Actions run #472 (commit `aec503cc8fff6bd20865af9c28f3692fff73bf25`).
- [x] WPF test suite passed: 106 passed, 0 failed, 0 skipped. The new recalled-sale integration test passed for first import and repeated delivery.
- [x] Flutter sync/invoice workflow passed on commit `21c6f24bb6cafb305fb8291ee4aeaabe1b04a8cb`; both Ubuntu and Windows jobs succeeded.
- [x] Final WPF validation on commit `70d3352a77736672c101c6e4c223d9c62b014f96` succeeded: Release build 0 warnings/0 errors and 106/106 tests passed. Actions run: https://github.com/magscacoffice/general_store_pos/actions/runs/45009832493.
- [x] Added a focused Flutter integration test for Android applying a Windows-master recalled-sale revision, replacing invoice items and Khata ledger rows, and replaying the same snapshot without duplicates. Actions run #128 passed 23/23 tests on both Ubuntu and Windows: https://github.com/magscacoffice/general_store_pos/actions/runs/45009965919.

## Sale-linked ledger reconciliation and stale revision guards (2026-11-22)

- [x] Android and Windows recalled-sale edit paths emit `sale_ledger` tombstone links for each replacement credit/receipt row. Importers use these links to gate ledger entries against the accepted sale revision. The schema-v2 snapshot shape and SQLite schema v18 remain unchanged.
- [x] WPF and Android importers use the tombstone links to prevent ledger rows from a rejected/stale sale revision from being imported; no unknown columns are passed to SQLite.
- [x] Android master-state import now compares incoming and local sale revision high-water marks. A stale master revision or same-revision divergent bill is not allowed to replace local sale items; customer-linked returns and customer changes remain protected.
- [x] Validation complete for sale-ledger tombstone association and WPF local marker assertions. Flutter run #134: 23/23 tests passed on Ubuntu and Windows; analyzer step succeeded with 10 info-level lint suggestions. WPF run #492: Release build 0 warnings/0 errors and 106/106 tests passed.

## Final validation — recalled-sale sync protocol (2026-11-22)

- [x] WPF Release build: 0 warnings, 0 errors.
- [x] WPF tests: 106 passed, 0 failed, 0 skipped. Actions run #492: https://github.com/magscacoffice/general_store_pos/actions/runs/45010853799
- [x] Flutter tests: 23 passed on Ubuntu and 23 passed on Windows. Actions run #134: https://github.com/magscacoffice/general_store_pos/actions/runs/45010828018
- [x] Flutter analyzer workflow step succeeded. It reported 10 info-level lint suggestions (not analyzer errors); these include existing formatting/deprecation suggestions outside the sale-revision logic.
- [x] Schema-v2 Drive envelope and SQLite schema-v18 remain unchanged; no new columns or build artifacts.
- [ ] Physical Android/Windows device tests and real Google Drive account round-trip remain pending. Do not mark Drive sync production-accepted until those tests and the business-case matrix are completed.

## Mandatory app versioning rule — Android and Windows (2026-11-22)

- [ ] **Every new Android or Windows app release/version must include an updated version number.** Do not prepare or publish a new app version while its version metadata still identifies the previous release.
- [ ] Before each Android release, update and verify the Flutter app version/build metadata (the `version:` value in `pubspec.yaml`, including its build number where applicable).
- [ ] Before each Windows release, update and verify the WPF application/package version metadata consistently (assembly, file and installer/package version fields that are used by the actual release workflow).
- [ ] Keep Android and Windows version numbers documented together in `PROJECT_UPDATE.md` for every coordinated release, clearly identifying each platform's version and build/release number. If only one platform is released, update and document that platform without falsely changing the other platform's release version.
- [ ] Follow the repository's existing versioning scheme; inspect the current configuration before choosing the next number. Increment versions for actual app releases, not for every source commit or documentation-only change.
- [ ] Verify the version shown in app/package metadata matches the version recorded in `PROJECT_UPDATE.md` and the release artifact/manifest before marking a release complete.


## Coordinated test release preparation (2026-11-22)

- [x] Android test release version bumped to **1.0.1+2** in `pubspec.yaml`.
- [x] Windows WPF test release metadata set to **1.0.1** (assembly/file version **1.0.1.0**, informational version **1.0.1-test**).
- [x] Windows CI workflow packages a self-contained unsigned x64 test ZIP after successful Release build and tests; artifact retention is 30 days.
- [x] `.github/workflows/build-android-test.yml` builds and uploads the unsigned Android test APK; signing/release-key setup remains separate.
- [ ] Dispatch the manual unsigned Windows installer validation workflow only for this explicitly authorized test release; production signing is not included.
- [ ] Verify both platform workflows on `main` after merge. This is an unsigned acceptance release only; it is not production approval.
- [ ] Physical Android/Windows and Google Drive acceptance remains pending.


### Test release workflow follow-up (2026-11-22)

- [x] Windows main-branch CI now compiles and uploads both the unsigned self-contained x64 ZIP and unsigned Inno Setup installer for version 1.0.1.0 after Release build/tests pass.
- [x] Android main-branch CI builds and uploads the unsigned APK for version 1.0.1+2 after Flutter tests pass.
- [x] Owner confirmed the latest test artifacts had been checked before authorizing the PR #8 merge on 2026-12-01.
- [x] Owner deleted all older development branches on 2026-12-02. A single temporary working branch for PR #9 was created for this follow-up and must be removed after merge.
- [ ] Production signing and physical device/Google Drive acceptance remain pending.


## Owner-requested follow-up — restore Wholesale customer option & cross-platform manual backup restore (2026-11-26)

- [x] **Restore the Wholesale customer option** in both Android Flutter and Windows WPF. Wholesale is selectable in New Sale and customer management; legacy database compatibility, wholesale pricing fallback/cost floor, discounts, payment, balances and sale posting are covered by regression tests.
- [x] **Manual cross-platform backup restore:** Android-exported SQLite .db backups are selectable in Windows WPF Restore from File. The restore path validates schema v18/integrity, creates a verified safety backup, stages a separate file and atomically switches `.active_database`; the live database is never overwritten.
- [ ] Confirm Android-generated backup files can be located/copied to Windows (USB, file transfer, or other user-managed method) and the Windows Restore UI accepts them without requiring Drive sync. Keep this an explicit manual restore operation; do not automatically overwrite or merge data.
- [x] WPF regression tests cover Android-style SQLite .db restore without a Windows sidecar, schema-v18/integrity checks, current database preservation on invalid backup, and Wholesale pricing/accounting behaviour. Physical Android-export → Windows restore acceptance remains pending.
- [ ] Do not generate APK, Windows ZIP, installer, or other build artifacts for these documentation-only notes. Implement and validate later as a consolidated change.


## Owner follow-up — Wholesale restoration + Android-to-Windows manual backup (2026-11-26)

### Source implementation reviewed

- [x] Wholesale customer type is available in Android Flutter New Sale and Parties screens, and Windows WPF New Sale/customer account management.
- [x] Customer type switching is blocked while a sale cart contains items, so changing retail/wholesale pricing cannot silently reprice an existing cart.
- [x] Wholesale defaults use a positive product wholesale rate; otherwise fall back to retail. Default sale rate is not allowed below purchase cost.
- [x] Wholesale customer filtering, account creation/reclassification, sale customer type, discounts, cash/partial payment, received amount, due balance, Khata receipts and stock posting are covered by regression tests.
- [x] WPF tests cover Wholesale cash and partial sales, same account balance/receipt reconciliation, purchase cost updates and Wholesale rate floor/fallback.
- [x] Android manual backup restore supports a user-picked SQLite .db file, validates integrity and required POS tables, stages it, and preserves rollback/safety-copy handling before active-database switching.
- [x] Windows WPF Restore from File accepts Android/Windows SQLite .db backups; the service validates schema v18/integrity, accepts Android exports without a Windows .sha256 sidecar, makes a verified safety backup of the current Windows DB, stages a separate restore file, verifies the source did not change during staging, and atomically updates .active_database. The live DB is not overwritten.
- [x] Existing regression tests include Android-style no-sidecar restore, current-database preservation, corrupt sidecar rejection without pointer change, and Wholesale pricing/accounting cases.

### Uploaded backup inspection (reference only; not committed)

- [x] User-provided khan_baba_backup_20261126_1932.db was inspected. PRAGMA integrity_check returned ok; SQLite user_version is 18; expected POS/sync tables are present.
- [x] The backup retains a Wholesale customer classification and existing product wholesalePrice values, so required feature data is present.
- [x] Uploaded database was not added to repository or test fixtures; customer/product data is not committed.

### Validation and release status

- [x] WPF source validation succeeded on feature branch (Actions run #45841042200; Release build + test step succeeded; packaging skipped on push validation).
- [x] Android test/build and Flutter POS tests succeeded on branch commit 934b595d (runs #45840058922 and #45840059000); push validation did not produce APK.
- [ ] Verify restoring this exact backup on a Windows PC, restart WPF, and check customer/product/sales/Khata data. Physical testing is not covered by CI.
- [ ] Test Android backup export → USB/file transfer → Windows manual restore → app restart and verify Wholesale defaults/history/Khata.
- [x] Owner authorized merge to main and Windows EXE + Android APK artifact generation on 2026-11-26. Main-branch CI artifact workflows will generate unsigned test builds; physical acceptance remains pending.


## Owner-reported current issues — Windows WPF (2026-11-30)

- [x] **Windows WPF printing code path:** Default Save & Print/F9/Ctrl+P now uses Windows PrintDialog/driver output with a dynamic 80mm receipt document; RAW ESC/POS remains an explicit alternate and Test Print uses the driver path. Physical printer output remains unverified until tested on the owner's Windows PC.
- [x] **Wholesale customer option visibility:** WPF New Sale displays/selects `Wholesale Customer` while preserving the backend value `Wholesale`; customer-add uses the same mapping. Pricing, fallback, cost floor and accounting behaviour have regression coverage. Owner checked the latest post-fix artifact; physical installed-PC acceptance remains separate.
- [x] Code fixes were included in the Windows test build version 1.0.1 (assembly/file 1.0.1.0); owner confirmed checking the latest artifact. Physical printer output and installed-PC acceptance remain pending.
- [ ] Keep Android unchanged unless a shared logic fix is necessary and explicitly validated. Accumulate these fixes with related project changes; no standalone artifact/build is authorized by this note.


## Fix implementation — WPF printing + Wholesale visibility (2026-11-30)

- [x] **Windows-driver print path added:** The main WPF invoice-print action, F9/Ctrl+P and Save & Print now use the standard Windows PrintDialog/driver path instead of silently sending a RAW ESC/POS job. Receipt text is rendered as an 80mm WPF FlowDocument with a dynamic receipt height, aligned store header/net total and monospace bill rows.
- [x] **RAW ESC/POS retained as an explicit alternative:** The separate “Raw ESC/POS Receipt” action remains available for thermal printers that support direct ESC/POS commands; it is no longer the default Save & Print path.
- [x] **Test Print changed to driver printing:** The printer test button now opens the Windows driver print path, so it can distinguish a Windows driver/queue issue from the optional RAW thermal path.
- [x] **Wholesale option made more visible:** The New Sale customer-type selector now displays “Wholesale Customer” while preserving the backend value Wholesale. Walk-in and Khata are also displayed with clearer customer-facing labels. The customer-add dialog uses the same visible label/value mapping, so saved type and sale-posting values remain unchanged.
- [x] **Regression tests added:** Test the visible Wholesale label/internal value mapping and the generated WPF receipt document's 80mm width, height/content and centered header/net total.
- [x] Added an artifact-free validation workflow .github/workflows/validate-wpf-print-wholesale.yml for this fix branch; it runs restore, Release build and WPF tests only. It does not publish ZIP/installer/APK artifacts.
- [x] GitHub Actions run #7 (run ID 46389281616) passed: Release build 0 warnings/0 errors and 114/114 WPF tests. The first validation run caught an escaped-newline compile error in the document builder; it was corrected and the final run passed. No local .NET SDK was available, so validation was performed by Actions.
- [ ] Physical Windows PC test is still required: verify Windows PrintDialog, selected/default queue, custom roll size, full bill output, header/net-total alignment, paper feed/cut and both driver and RAW modes on the actual printer. Verify Wholesale Customer appears on the installed app, filters the matching accounts and applies wholesale rate/fallback/cost floor correctly.

- [x] Android no-artifact validation workflow #389 (run ID 46389281604) also passed; no APK was generated.
- [x] Draft PR #8 opened for review: https://github.com/magscacoffice/general_store_pos/pull/8. It remains unmerged per the owner-side acceptance rule.
- [x] Owner explicitly approved merging PR #8 after checking the latest artifact on 2026-12-01. This approval does not mean physical printer output has been verified; do not claim that hardware acceptance is complete.


## Pending code completion — Drive dependency retry integration coverage (2026-12-02)

- [x] Re-audited the current main source after the owner removed all previous branches. The current merge service already defers purchases when a referenced supplier is missing, defers sale returns when their customer or parent sale is missing, and counts expenses/reminders without stable sync IDs as deferred. The older source-review findings above are superseded by the later implementation entries.
- [x] Added schema-v18 integration tests that build a real disposable POS database, export a device snapshot, deliver a purchase before its supplier, verify the snapshot remains pending, add the supplier, retry, and assert the purchase is imported exactly once.
- [x] Added the matching out-of-order sale/customer/return test, including duplicate snapshot delivery and assertions that the sale and return are linked to the resolved customer.
- [x] WPF Release build succeeded with 0 warnings and 0 errors; all 117 WPF tests passed (including all three new retry tests) on Actions run #17: https://github.com/magscacoffice/general_store_pos/actions/runs/46774096990.

- [x] Added a third schema-v18 integration test proving expenses and reminders with missing stable IDs keep the snapshot pending, then import exactly once after stable IDs arrive.
- [x] Confirmed: these tests exercise the local snapshot merge/import path against disposable schema-v18 databases. They do not replace live Google OAuth, real Drive upload/download, two-device offline/online, or owner-side accounting acceptance.
- [x] No APK, Windows ZIP, installer, or release artifact was generated for this test-only milestone.

## Owner-approved follow-up — Windows Drive OAuth token exchange (2026-12-03)

- [x] Reproduced the source-level cause reported by the owner: the Windows WPF OAuth authorization-code and refresh-token forms omitted `client_secret`, while the Windows build used the configured OAuth client ID.
- [x] Updated both token-exchange forms to require and send the configured client secret. Updated unit tests to assert the secret is included in both requests.
- [x] Windows packaging workflows now require the GitHub Actions repository secret `GOOGLE_WINDOWS_CLIENT_SECRET` and write it to the packaged app's `GoogleOAuthClientSecret.txt` at build time. The secret is not committed to source or printed in workflow logs.
- [ ] Verify the repository secret is set to the secret belonging to the matching **Desktop/installed-app OAuth client**. Do not use a Web application client secret in a distributed desktop app. A native app's bundled client credential is not a secure place for a confidential web-client secret.
- [ ] Build and download a new Windows test artifact from this fix; the previously downloaded artifact does not contain the new token-exchange code/configuration.
- [ ] On a disposable database, connect the same Gmail account used by Android, verify initial authorization, then run Android→Windows and Windows→Android sync, duplicate-delivery, offline/retry and conflict checks. Keep live store data untouched until acceptance passes.
- [ ] Live OAuth and two-device acceptance are still pending; do not mark Drive sync production-accepted based on CI alone.


## Owner-requested Windows cashier workflow fixes (2026-12-03)

- [x] **Unknown barcode handling:** after an exact barcode lookup and product search return no match, prompt the Admin to add the scanned barcode to inventory. Prefill the barcode in the existing product editor, validate uniqueness, use the existing inventory safety-backup/create path, and add the item to the cart only when the new product has available stock. Non-admin users receive an Admin-required message. Fuzzy matches are shown for explicit selection and are never silently added as a different product.
- [x] **Manual sale-rate entry:** entering the Rate cell clears its editor so the cashier can type a replacement value. The rate binding commits after editing (not on each keystroke). Any rate below purchase cost is clamped to purchase cost + 5%, rounded to two decimal places; the same minimum applies to the default retail/wholesale sale rate and restored cart lines.
- [x] **Cart arrow-key editing:** Up/Down moves between cart rows; Left/Right moves between editable quantity and rate cells and starts editing. Left/Right remain normal caret keys while a value editor is active. Blank rate edits resolve to the 5%-above-cost minimum.
- [x] **Pending bill navigation:** F3 cycles to the next saved pending bill and Shift+F3 to the previous one. The active draft is persisted before switching. F5 remains New Bill. The shortcuts are shown beside the pending-bill selector and in F1 help.
- [x] Android Flutter source is unchanged; these are Windows WPF cashier-workflow changes.
- [ ] WPF Release build and all regression tests must pass on GitHub Actions before merging. Verify unknown-product add with Admin/non-Admin, duplicate barcode rejection, stock-zero handling, 5% floor, rate editing, arrow-key navigation, pending bill cycling and draft preservation on a disposable schema-v18 database.
- [ ] Owner must verify scanner keyboard-wedge behaviour, cart editing and pending bill navigation on the actual Windows cashier PC. CI is not a substitute for real-device acceptance.
- [ ] Do not generate Windows ZIP/installer/APK artifacts for this code-validation PR; create requested real-device test artifacts only after the owner authorizes the build.

## Client Khata & Billing Updates — Android + Windows (2026-12-04)

**Scope and precedence**
- This client request applies to both supported clients: Android Flutter/Dart and Windows native C# WPF under `desktop-wpf/`. Do not reintroduce Flutter Windows, WinUI, MAUI, web wrappers, or a second database.
- This section supplements, and does not override, the existing local-first, schema-v18, transactional posting, sync compatibility, grouped-commit, and no-artifact-unless-authorized rules. Keep `PROJECT_UPDATE.md` as the canonical project rules/status file (the repository file is uppercase; do not create a duplicate lowercase file).
- Preserve the exact SQLite v18 table/column names, IDs, database paths, pending-bill format, sale posting, sync IDs, tombstones and Drive snapshot envelope unless a separately documented, tested, backward-compatible migration is required. Do not write a second independent customer balance source; derive/reconcile each customer's balance using the existing party/Khata ledger and transaction services.
- Keep local-first behavior. Do not introduce Firebase/Firestore business-data sync or send customer data/attachments to an unapproved service. All sale/stock/accounting changes must use existing atomic service/repository transaction patterns and be idempotent under sync replay.

### Customer Khata list and navigation
- [ ] Customer Khata is the primary ledger workflow. Keep Customer Khata front and center; remove or avoid Supplier, Bank Account and All Records tabs from this customer-ledger workflow unless they are an existing core setting outside the ledger.
- [ ] Show the current total customer count at the top of the customer list.
- [ ] Provide a prominent, focused search field at the top with immediate/debounced-as-needed local filtering by customer name and phone (and other existing searchable customer identifiers such as alternate phone/CNIC where available). Search must not require a submit button or network request.
- [ ] Android and WPF must use equivalent labels, search behavior, empty states and customer-selection semantics; preserve existing customer types and Wholesale behavior.

### Individual customer Khata screen — clean ledger
- [ ] A customer's Khata screen must show that customer's identity/profile, running net balance and only that customer's chronological debit/credit ledger entries.
- [ ] Use clear Urdu/customer-facing debit/credit wording equivalent to **آپ نے ادا کیے** and **آپ نے وصول کیے**, with unambiguous direction and amount.
- [ ] Remove/hide Report generation actions/screens, payment Reminder actions/popups, SMS actions/settings toggles, and scheduled reminder/follow-up-date dialogs from the individual Customer Khata screen. Do not delete unrelated core reporting/reminder modules or their data unless separately requested.
- [ ] Keep quick entry and direct item/bill recording available without leaving the customer's Khata.

### Customer entry modes and attachments
- [ ] Manual entry: clean amount field with Rs currency label and numeric/calculator keypad; validate positive amount, entry direction/type, date and note according to existing rules.
- [ ] Item entry: action labeled **ائٹمز شامل کریں**; allow one or multiple active inventory items, item-name/barcode search, barcode input where the platform supports it, available stock and current sale rate display, quantity/rate editing, and an Admin-authorized add-new-item path where supported by existing inventory permissions.
- [ ] Item-linked entries must use existing sale/purchase/stock posting services as applicable. Validate stock and cost/rate floors; update stock, sale records, customer ledger and due balance atomically. Never create a ledger-only item bill that bypasses inventory/accounting posting.
- [ ] Voice note: expose **وائس نوٹ منسلک کریں** / Voice only where microphone permission and supported recording/storage APIs are available. Persist an attachment reference tied to the exact customer ledger/bill entry, handle permission denial/cancel/retry, and do not silently discard a successfully recorded note.
- [ ] Gallery/receipt: provide an image picker for attaching a receipt/photo to the exact entry when supported by the platform. Respect user-selected files and permission/privacy controls; preserve original image bytes and a durable attachment reference.
- [ ] Save action labeled **محفوظ کریں** must commit the entry and any linked sale/items in one safe transaction where possible, immediately refresh the customer's ledger and balance, and retain the attachment reference after app restart.
- [ ] Before implementing attachment persistence, inspect existing media/attachment storage and sync contracts. Do not store large audio/image bytes in free-form notes or silently change schema/sync payload. If a new attachment table or snapshot field is required, document a versioned backward-compatible migration, file lifecycle/cleanup, backup/restore and Android↔Windows transfer behavior before code; maintain compatibility with schema-v18 devices and old snapshots.
- [ ] Android and Windows must support equivalent attachment viewing/playback and persistence where their native APIs permit. Clearly handle unsupported codecs/file types, missing files, permission denial, deleted source files and sync conflicts without corrupting the ledger.

### Customer profile/details
- [ ] Each customer profile remains scoped to the selected customer and supports Name, Phone, Alternate Phone, CNIC and Address where fields are present in the current model/database.
- [ ] Do not add SMS, reminder, installment or follow-up fields/controls to the customer profile unless required by an existing documented core workflow. Do not show another customer's details or ledger when switching customer IDs.

### Direct customer bill creation
- [ ] From an individual Customer Khata, the user can select inventory items and create/post a bill directly for that customer, without navigating to a separate New Sale screen and manually re-linking the customer.
- [ ] The resulting bill, bill items, stock movements, payment/credit rows and customer ledger links must all reference the selected customer and appear in that customer's history after app restart and sync.
- [ ] A direct Khata bill must obey the same pricing, discount, payment, due-balance, stock availability, role/permission, sale-return and transaction rollback rules as the standard New Sale workflow.
- [ ] Android and WPF must produce equivalent accounting results and sync identifiers for the same user action. Replayed snapshots must not duplicate the bill, item movements, attachment references or ledger rows.

### Acceptance criteria / validation gate
- [ ] Android Flutter analyzer and focused unit/widget/integration tests pass; test customer count, instant search (name/phone/alternate phone/CNIC), customer isolation, debit/credit direction, manual keypad validation, multi-item bill, barcode/search, stock decrement, low-stock/out-of-stock and unauthorized add-item cases.
- [ ] WPF Release build has 0 warnings/0 errors and all WPF tests pass; test equivalent list/search/ledger/manual/item flows, keyboard navigation/focus, and customer isolation on a disposable schema-v18 database.
- [ ] Cross-platform tests verify direct Khata bill → stock and ledger consistency → app restart → Android/Windows snapshot exchange → duplicate delivery without double posting; test partial payment, full payment, returns, deleted/missing customer/product, stale/conflicting snapshot, and rollback on any failed linked write.
- [ ] Test voice/image attach, cancel, permission denied, app restart, backup/restore, file missing and supported sync/transfer path on both platforms. Do not claim attachment sync is complete until an actual Android↔Windows transfer test passes.
- [ ] Confirm the Customer Khata screen contains no Report, Reminder, SMS or scheduled follow-up popup/action; confirm existing global reports/reminders remain intact and unrelated data is preserved.
- [ ] Update this file with actual modified paths, test results, CI run links and remaining physical-device acceptance. Do not mark feature complete based on source edits alone.
- [ ] No APK, Windows ZIP, installer or other artifact is generated unless separately authorized by the owner; accumulate related implementation and documentation changes into a consolidated branch/PR.

## Implementation checkpoint — Customer Khata & direct billing (2026-12-04)

### Source changes in draft PR #12
- [x] Flutter Customer Khata list now displays customer count and has instant local search by name/phone (also searches alternate phone/CNIC if those fields are present in a compatible record).
- [x] Flutter individual customer ledger was simplified: statement/PDF/share/report actions removed from the screen; manual debit/credit entry with Rs. amount and calculator keypad added; the Add Items action opens the existing New Sale workflow with the selected customer prefilled and Credit selected by default.
- [x] Flutter `DBHelper.recordKhataManualEntry` updates customer balance, creates a stable-ID `khata_transactions` row and queues both transaction and party updates atomically; manual debit increases due balance, manual credit reduces it and cannot exceed current due.
- [x] Windows WPF Customer Khata retains name/phone instant search, displays total customer count and filtered count, and no longer exposes the WhatsApp reminder action from this workflow.
- [x] WPF individual ledger no longer displays report/statement copy/PDF actions. It now has manual debit/credit entry with calculator keypad and an Add Items Bill action.
- [x] WPF direct customer bill composer searches inventory by name/barcode, shows stock and rates, supports multiple items and quantity/rate entry, defaults to Credit, allows Cash/Partial, and posts through the existing `SalePostingService` transaction so sale, stock and customer balance remain linked.
- [x] WPF manual Khata entries use a verified pre-write backup, update the party balance and ledger transaction in one SQLite transaction, and distinguish manual debit/credit in the ledger balance math.
- [x] Added WPF manual debit/credit semantics tests. No SQLite schema version/table/column changes and no release artifact were created.

### Validation recorded for commit `0241bb13f272ef1c4973f12f293c0a6a684c7b61`
- [x] Android analyzer + Flutter tests passed: Actions run `47262663413` (no APK/artifact).
- [x] WPF Release build/package validation and WPF regression tests passed: Actions run `47262663418`; packaging steps were skipped for this PR.
- [x] Focused WPF validation passed with **122 tests, 0 failed**: Actions run `47262663873`.
- [ ] The calculator keypad and final documentation checkpoint were committed after the above validation. Re-run Android and WPF validation on the latest PR head `85836e9cfaaecb111ddaa2ba5468fa7776b48381` before merge.

### Remaining required work — do not mark the whole client request complete
- [ ] **Customer profile fields:** Current schema-v18 `parties` table has only name, phone, type, customer_type, sync_id and balance; Alternate Phone, CNIC and Address are not persisted. Design and test a backward-compatible additive migration and cross-platform sync mapping before exposing editable profile fields.
- [ ] **Voice/image attachments:** Current ledger schema stores a text note only; it has no durable attachment entity, media file lifecycle, backup/restore handling or Drive snapshot file-transfer contract. Implement recording/gallery selection plus attachment persistence and Android↔Windows transfer only after a versioned, backward-compatible attachment design is approved and tested. Do not store media bytes or private absolute paths in the note field.
- [ ] Acceptance tests still required on actual Android/Windows devices: barcode scan, stock validation, partial/full payment, direct Khata bill, customer isolation, app restart, backup/restore, duplicate snapshot replay, offline sync/conflict and attachment lifecycle once implemented.

### Direct Khata bill picker refinement (2026-12-04)
- [x] WPF customer bill item results display product name, exact barcode, available stock/unit, retail rate and wholesale rate.
- [x] Added an Admin-permission-guarded **Add New Inventory Item** action directly in the Khata bill picker; after the inventory window closes, the item search refreshes.
- [ ] Revalidate this latest direct-bill picker change on the current PR head before merge; CI must not be inferred from an earlier commit.


## Owner-requested Khata ledger sharing and product-picker usability (2026-12-04)

**Applies to Android Flutter and Windows native WPF.** Implement these requirements in both supported clients with equivalent ledger totals, share options, and product selection behavior. Keep the existing schema-v18/accounting/sync contracts unless a separately documented migration is necessary.

- [ ] **Ledger totals at the bottom:** Show clearly labeled cumulative totals for customer debit/amounts the shop has given or sold on credit (**آپ نے دیے / لینا ہے**, use the established ledger direction) and customer credit/amounts received (**آپ نے لیے / دینا ہے**, verify wording/direction against existing accounting semantics). Also show the final/current outstanding balance at the end of the ledger. Use the existing transaction signs and balance calculation; do not calculate totals by summing displayed rounded strings or invert debit/credit.
- [ ] **Share current entry bill:** Each ledger entry that represents a posted bill/sale must offer a share/send action for that specific bill/receipt. Include correct customer, invoice/entry date and number, item details where available, amount, received amount and due/balance. Manual debit/credit entries must not be mislabeled as item bills.
- [ ] **Share complete ledger as PDF:** Provide an explicit action to generate and share the selected customer's complete ledger PDF, including chronological entries, debit/credit columns, cumulative/final balance and the ledger totals. PDF generation must be local and use the platform's supported share sheet/intent; do not silently send customer data to an external service.
- [ ] **Share total-balance reminder:** Provide a separate action to compose/send a customer balance reminder showing the customer's current outstanding amount and relevant customer/balance details. Use the OS share sheet/WhatsApp share intent when available; user must choose the recipient and confirm sending. Do not claim a WhatsApp message was delivered unless the platform confirms it.
- [ ] **Manual Khata product picker keyboard/mouse behavior:** In the item selection list, pressing Enter on the focused/selected product adds that product to the current bill/entry. Double-clicking a product also adds it. Keep the existing Add button as an accessible fallback. Prevent duplicate accidental additions from a single double-click/Enter event, retain focus/search usability, and enforce stock, price floor and Admin inventory permissions.
- [ ] **Validation:** Test entry-level bill sharing, full-ledger PDF share, balance reminder composition, ledger totals against known debit/credit fixtures, Enter and double-click add behavior, stock and permission restrictions, cancellation/no WhatsApp installed, and customer isolation on Android and WPF. Validate PDFs and shared text on real devices where possible.
- [ ] Update this file with exact modified paths, CI results and artifact links after implementation. Do not mark the requirements complete or provide a test artifact containing only the documentation change; Windows ZIP and Android APK must be built from the same validated feature checkpoint and must be clearly labeled test builds.
