# MediPOS — Product & Backend Specification

Compact source of truth for product scope, backend requirements and domain rules. Preserve IDs in code/tests/commits when useful.

## 1. Product scope
MediPOS is a multi-tenant SaaS for independent pharmacies/boticas in Peru, initially targeting 1–5 branches per tenant. It prioritizes fast selling, trustworthy stock, batches/expiration, cash control, transfers, commissions, actionable reporting and limited offline contingency.

MVP principle: a feature should clearly help **sell faster**, **avoid money loss**, or **give the owner control**.

Not MVP: full accounting/payroll/advanced AR/AP/CRM, loyalty, patient clinical history, marketplace between unrelated businesses, large chains, diagnosis/symptom recommendations, automatic banking validation for Yape/Plin, generative AI in critical operations.

## 2. Actors
- **Superadmin**: tenant/license lifecycle, audited support, technical platform visibility, controlled purge.
- **Owner**: full tenant access across authorized branches, operations, configuration and reports.
- **Pharmacist (QF)**: operational selling/inventory/lot/transfer actions in assigned branches.
- **Cashier**: selling, product search, own cash session, internal ticket and allowed transfer actions; no managerial costs/reports.
- **System**: FEFO, alerts, commissions, sync, reports, queues and audit automation.

The Owner starts at the management dashboard and retains the existing administrative and operating modules. Pharmacist starts at Products and sees Products, Purchasing and Receiving, POS, Cash, Transfers, Notifications and Contingency. Cashier starts at POS and sees POS, Cash, Transfers, Notifications and Contingency. A direct URL and a branch switch use the same role boundary. Module visibility does not change permission to perform an operation. Offer a botica switch only after the session directory confirms another active botica with an available license.

## 3. Core domain rules
- **BR-001** Tenant A never reads/modifies Tenant B private data.
- **BR-002** Stock is changed only in the same transaction that creates `StockMovement`.
- **BR-003** Server rejects online operations that would make stock negative; offline conflicts go to reconciliation.
- **BR-004** Medication outbound allocation proposes FEFO.
- **BR-005** Standard MVP expiration alert: 30 days.
- Expiration alerts and FEFO apply to every dated lot. Lot and product queries distinguish physical, reserved and sellable quantities. Inventory capital uses the documented source cost of the lot and shows expired, reserved and sellable capital within physical stock. Dispatched stock is valued separately in transit at the destination until receipt.
- **BR-006** Mixed-payment sum must equal sale total exactly.
- **BR-007** Voided sale is not deleted; compensate/reverse and audit.
- **Provisional MVP decision — functional validation pending (not original BR-007):** cash refunds must not exceed current expected cash under the original CashSession lock, including cash-transfer inflows/outflows; retry after sufficient cash arrives.
- **BR-008** Transfer flow: requested → approved → dispatched → received/cancelled.
- **BR-009** Batch/expiration traceability is preserved across transfers.
- **BR-010** Commission belongs to seller/line and is compensated on void.
- **BR-011** Operational access requires valid license, active membership, role, and a current work window for the assigned branch. Existing administrative and authorized recovery exceptions still apply.
- Branch administration requires Owner access and a current license. Rename, deactivate and reactivate preserve the branch identity and create an audit record. Deactivation requires an alternate main hub and at least one active branch. An open cash session, draft sale or purchase, unfinished transfer or pending sync event blocks deactivation. Inactive branches still consume the license quota and retain recorded stock and history. Operational directories and POS availability use active branches, while historical reports and authorized receipts continue to resolve the original branch.
- **BR-012** Retail/wholesale prices are tenant-private, never global catalog data.
- **BR-013** Non-pharmaceutical retail products do not require medicine composition fields.
- Productos opens the shared identity form directly and offers Registrar existencias for opening stock. Compras e ingresos uses the same identity form from its worksheet. Owner uses the same line contract for manual or XLSX purchases and existing merchandise. Multibranch inventory stays in tenant custody until a complete distribution is confirmed. Single-branch intake assigns the stock in the same transaction.
- The Owner manages suppliers in context and can access historical supplier documents and outstanding purchase obligations. Prior authorized reads and archived UBL remain available. Presentations use versioned configuration. SUNAT/CPE remains disabled for this workflow.
- An expiration correction requires Owner authorization, a reason and an audited revision of the source intake lot. It applies to the same origin in custody, every branch, reserved stock and in-transit goods. The lot code, original documents, quantities, costs and sales history are preserved. Sellable availability and FEFO use the effective expiration.
- **BR-014** Internal ticket and electronic tax document are separate concepts.
- **BR-015** Owner may see consolidated branches; cashier only operationally necessary data.
- **BR-016** MediPOS does not store Google credentials; use OIDC/session mechanisms.
- **BR-017** License enforcement is server-side; hiding UI is insufficient.
- **BR-018** Offline events carry idempotent UUID and local/server time context.
- **BR-019** Multi-device prolonged offline cannot guarantee global consistency; surface this state and reconcile.
- **BR-020** Full tenant purge requires controlled process, verification and appropriate confirmation/export policy.

Pharmaceutical equivalence is inventory/dispensing assistance only: same normalized active ingredient set + strength + dosage form (+ route when available). Never label it as medical recommendation.

## 4. Functional requirements
Priority: P0 MVP mandatory, P1 immediately after/optional integration, P2 later.

### Tenancy & licensing
- **FR-LIC-001 P0** Create tenant with configuration and associated license.
- **FR-LIC-002 P0** Configure start, expiration, state and branch limit; backend enforces license.
- The authenticated botica directory projects the effective license state and dates only for active memberships on the requested page. The server clock determines current, expiring, expired, suspended, scheduled and restricted states. The expiry instant is exclusive, including for trials. A current license with at most seven remaining 24-hour periods, rounded up to a whole day, warns without denying access.
- The selector, branch entry and commercial workspace show the specific license restriction. The existing access queries reverify the server deadline and recover after renewal within the same session. Pending operations and historical data are preserved under the existing permissions, including the authorized closure export exceptions.
- New offline sales require a server-verified lease within the current document's monotonic deadline. An offline reload preserves pending events and requires fresh verification before creating another sale. The server reauthorizes the license before accepting any queued operation.
- **FR-LIC-003 P0** Renew/extend license preserving audited history.
- Term-based creation accepts a 7-day Trial or active plans of 1/3/6/12 calendar months. The server calculates expiration from the submitted start instant. Calendar terms preserve the local time in America/Lima and take the last day of a shorter month. Store the exclusive end in UTC.
- A term-based renewal uses the greater of current expiration and server time. It requires the observed expiration and preserves status and branch limit. A stale observation produces a conflict. Explicit-date clients and previously issued licenses retain their terms.
- **FR-LIC-004 P0** Suspend/reactivate license and block disallowed operations.
- **FR-LIC-005 P0** Controlled tenant purge without private-data orphans.
- **FR-LIC-006 P1** Superadmin dashboard for tenants/license expiration/state.

### Legal entities & branches
- **FR-TEN-001 P0** One or more legal entities per tenant; branch linked to one.
- **FR-TEN-002 P0** Up to licensed branch limit; standard product max 5.
- **FR-TEN-003 P0** Independent inventory/cash by branch.
- **FR-TEN-004 P0** Owner consolidated/all-branch reporting.
- **FR-TEN-005 P1** Optional main/hub branch marker.
- A multi-branch Owner starts in the botica's global view unless a saved preference refers to a currently authorized branch. A single authorized branch keeps direct entry. Global admission uses the tenant access evaluation and requires Owner. Employees retain their assigned branches and operational modules.
- A scope change within a botica reuses the shell. Tenant directories, filters and editors stay mounted across scopes. Branch-bound reads and actions use the verified destination. Access is checked on scope changes, focus, reconnection and license or shift boundaries. Carts, cash sessions, drafts and pending writes stay in their original branch. Branch operations opened from the global view require an explicit authorized branch.
- Fiscal registration requires an eleven-digit RUC with the correct check digit and a legal name that contains more than digits and whitespace. Structural validation does not confirm SUNAT registration. Within the tenant, new RUCs must be unique and the license caps distinct operational RUCs. Branches can share an identity. Registry writes and corrections serialize under the license transaction. An assigned branch cannot be moved to another identity through fiscal registration or correction.
- Before fiscal history exists, the observed name and RUC are both preconditions for correcting either value. Commercial or fiscal history blocks the correction. New internal tickets save the branch's fiscal ID, name and RUC in the sale confirmation transaction. Historical tickets keep their original compatibility rule. New internal stock or cash transfers require the same fiscal entity.

### Identity & access
- **FR-AUT-001 P0** Google OIDC; no Google password storage.
- **FR-AUT-002 P0** Assign role and branches; API rejects unauthorized branch access.
- **FR-AUT-003 P0** Restrict protected operations by employee schedule.
- **FR-AUT-004 P0** Maximum two owners per tenant.
- **FR-AUT-005 P0** Deactivate employee without erasing historical references.

Administration of memberships, assignments and schedules requires an authenticated Owner. The initial Owner may only be provisioned by an independently authenticated platform administrator; inactive historical Owners do not reopen that initial provisioning path.

Employee onboarding uses a revocable Gmail authorization created by an active Owner under the botica's operational license. The authorization contains given names, surnames, the exact normalized Gmail address, either Cashier or Pharmacist as the role, and one or more allowed branches with work windows in Lima time for each branch. It appears in the Owner's directory as pending first sign-in and has no fixed expiry. A completed Google sign-in with a verified matching address claims it automatically, once, under the tenant license lock. The claim provisions one membership and role per botica, with branch assignments and their work windows in one transaction. The names belong to that membership and do not replace the shared Google profile. Earlier Gmail authorizations retain their recorded expiry. Historical link invitations remain available to authorized Owners for consultation and revocation.

The Owner's personnel directory combines worker memberships and pending Gmail authorizations. Search by name, surname or email applies before pagination. Correcting a pending authorization revokes and replaces it within one transaction and keeps its original record. Active Owners can update worker names, roles, branches and schedules, revoke pending authorizations, and deactivate, reactivate or archive workers. Archive removes the worker from the ordinary directory and keeps the shared Google identity and historical references. Worker maintenance cannot grant or modify the Owner role.

Operational access depends on current license, role, branch and schedule. A scheduled period includes its start and excludes its end. The server returns the authorized schedule and the next applicable entry when available. The client automatically rechecks on focus, reconnection and schedule boundaries. When commercial sessions are enabled, Owner cookies persist with a seven-day absolute limit and a twelve-hour idle limit. Verified activity in an authorized Owner workspace renews the idle window under CSRF protection. Employee cookies last for the browser session up to 48 hours and operations still require an active shift. Superadmin keeps the separate platform policy.

Work windows recur weekly in America/Lima. Editing a worker's branch assignments and work windows is transactional. New or changed schedules reject overlaps within a branch and across branches, including overnight and week boundaries, and permit adjacent windows. The next entry shown is specific to the selected branch. Pending Gmail authorizations compare schedules within the same Owner's boticas. At issuance or replacement, an exact Gmail address that uniquely identifies a verified Google account with an active worker membership may also be checked against the active boticas administered by that Owner. Independent Owners receive no availability signal at issuance. A verified Google claim, worker schedule replacement or reactivation checks the worker's active memberships by internal identity and reports only a conflict. An incompatible claim remains pending. Assign a legacy shared schedule to a single branch only when the existing assignment is unambiguous. Ambiguous history requires an explicit decision from the Owner. The editor defaults new entries to 08:00–20:00 and retains saved precision for untouched boundaries.

Initial Owner onboarding by email (SA1–SA2): the independently approved platform administrator may designate an unregistered Google email atomically with tenant/license creation. This persists a pending assignment, never a fictitious user or an active membership. Only a completed, server-validated Google login with `email_verified=true` and the exact normalized email may claim it, bound permanently to the real Google subject/internal user under the tenant license lock. No invitation link, prior login, manual UUID or second administrative approval is required. Pending recipients may be corrected/revoked by platform authority before claiming; historical Owners cannot be transferred through this flow. Trial begins at creation as before; an inoperable license leaves the assignment pending for a later verified login after license recovery. Email matching preserves dots and plus aliases. Commercial authorization and platform authority remain independent.

### Catalog
- **FR-CAT-001 P0** Global reference catalog + tenant-specific business products; price/cost/stock never global.
- **FR-CAT-002 P0** Distinguish medicine vs retail product.
- **FR-CAT-003 P0** Name/internal code/category/brand-lab/optional barcode/state.
- **FR-CAT-004 P0** Medicine composition, normalized strength, dosage form and sanitary registration when available.
- **FR-CAT-005 P0** Retail and wholesale price.
- Reference adoption assigns a tenant-unique internal SKU on the server and copies the published pharmaceutical data and category. An optional private barcode and commercial prices remain tenant-private. Automatic creation uses an idempotency key and a transactional receipt bound to the authenticated tenant, actor and membership. Existing branch-bound receipts and explicit SKU requests retain their contracts. Adoption and presentation configuration create the commercial product and units. Receipts and openings record stock and acquisition cost.
- **FR-CAT-006 P0** Product units/packages with exact conversion to base unit.
- Pharmacist Products lists the tenant's active business products even if the assigned branch has no stock. The read-only detail shows composition, effective retail and available wholesale prices per presentation, and physical and sellable stock, batches and expirations for the authorized branch. Internal codes and administrative costs belong to the Owner view. An unavailable reading is distinct from a verified zero. Commercial identity, category, price, unit and state maintenance remains Owner-only.
- **FR-CAT-007 P0** Tenant-local product when absent from global catalog.
- Products lists retail goods and medicines together, with category and text filters applied before pagination. The shared identity form creates the tenant SKU and initial sellable base presentation without stock and keeps its recoverable creation receipt. DIGEMID adoption retains the published reference and displays its pharmaceutical facts as read-only fields. The dosage form is stored separately from commercial packaging. New medicine presentation factors use whole sale units, and new names must include a letter. Existing factors and identifiers remain immutable. Permitted price overrides are stored per presentation. Custom price input requires the same presentation-pricing capability used by POS. The base-price editor submits its observed product revision. DIGEMID search can include tenant-specific adoption state for active and inactive business products. POS requires verifiable availability before offering an intact package.
- A commercial product, its internal code, prices and presentations are shared across the tenant. Owner availability reads return one authorized, paginated product projection with physical and sellable quantities in exact base units for the active branch scope. Its detail may display the branch breakdown. Physical quantities reflect recorded lots. Sellable quantities exclude expired lots and inactive products under existing inventory rules. A failed or unavailable read is shown as unverified. Global POS shows the commercial base price and consolidated availability with a read-only ticket.
- Registrar existencias opens the intake worksheet in opening mode without a supplier. Purchases use the Proveedor, Datos and Productos steps. The last step shows one row per lot and submits the worksheet directly. Purchases may combine acquisitions with required cost and existing merchandise with optional cost. Unknown cost remains null. Medicine requires the manufacturer's lot and expiration. Retail permits expiration per line. The server assigns separate tenant-scoped identifiers for the intake document and its lots. The Owner can edit the document identifier or leave it empty for automatic assignment at confirmation. History identifies opening and mixed intake while keeping historical documents accessible.
- The Owner history combines intakes, purchases and inventory openings. It searches supplier and identifiers and applies the optional exact or inclusive Lima business-date filter before server pagination. The history shows known amounts, identifies partial costs and links to the original document. Receipt and payment authority stays with the original operation.
- The intake workbook uses the wizard's line contract. Preview validates tenant, presentation and row data without creating products or stock. A row that needs a product must be resolved through an explicit catalog selection or contextual product registration.
- A single active branch receives the complete intake at confirmation. A multi-branch intake remains in non-sellable custody until the Owner confirms the complete distribution to active authorized branches. Historical openings, reservations and transfers keep their original state and recovery.
- **FR-CAT-008 P1** Curated candidates for global catalog.
- **FR-CAT-009 P0** Excel import with per-row errors and no invalid-row import.
- **FR-CAT-010 P1** Owner maintenance searches the private catalog by name, internal code, barcode, brand/laboratory or ingredient. Product type, category and active/inactive filters apply before pagination. Name matches rank before ingredient and other fields in the Owner directory, before pagination. The API retains the default unfiltered response and stable order within each priority. POS search and the global reference directory use independent queries.
- Owners can maintain private categories of their botica. Global categories remain centrally managed. New and renamed private categories are checked within the botica using case-, accent- and whitespace-normalized names. Historical categories keep their visible names and references. Tenant RLS governs the private directory, and database constraints prevent foreign-category assignment and use by global references. Deactivation blocks new assignments and preserves existing product history. A category card opens the first page of Products with its category filter applied server-side.

### Inventory, purchasing, batches
- **FR-INV-001 P0** Batch/expiration/cost/quantity/supplier traceability on pharmaceutical intake.
- **FR-INV-002 P0** Allocate sellable stock by earliest expiration, then creation time. Retail lots with no expiration are eligible after dated lots. Exclude expired quantities and reserved quantities from sellable balances and preserve physical balances for reconciliation.
- **FR-INV-003 P0** 30-day expiration alerts filterable by branch.
- **FR-INV-004 P0** Server prevents negative stock.
- **FR-INV-005 P0** Every stock change creates `StockMovement`.
- **FR-INV-006 P0** Audited manual adjustment with reason and before/after.
- **FR-INV-007 P0** Cost and potential-sale value for expiring stock.
- **FR-INV-008 P1** Simple historical-consumption replenishment suggestion; no automatic purchase.
- **FR-PUR-001 P0** The Owner can create, search, edit, deactivate and reactivate suppliers from the Abastecimiento directory. Search matches name or RUC and can include inactive records. Edits require the last observed revision and record an audit event. A supplier RUC tied to documentary history cannot be replaced. Inactive suppliers are excluded from new purchases. Existing purchases, obligations, cost observations and documentary snapshots retain their original identity.
- **FR-PUR-002 P0** Confirm multi-line purchases through one receipt workflow with idempotent posting of lots, movements and approved commercial changes. Manual capture and Excel share the reviewed input. A preview creates no stock. Credit balances and corrections use an administrative ledger independent of cash disbursements.
- **FR-PUR-003 P0** Catalog-assisted product entry during purchase.
- The medication directory opens the Abastecimiento receipt editor with the product selected. The UBL archive preserves original documents, lines, deduplication and links to existing purchases. It provides authorized historical reads. Previously admitted drafts and receipts keep their recovery contracts.
- **FR-PUR-004 P0** Purchase document/reference searchable.
  Purchase history can filter by recorded reference, supplier name or supplier RUC before pagination. An active supplier with a matching eleven-digit RUC and name is reused within the tenant. An ambiguous or conflicting RUC requires explicit supplier selection. The lookup compares stored identity and does not verify tax registration.
Manual purchasing operations require Owner, or Pharmacist with a valid license, active membership, assigned branch and permitted schedule. Reference queries by Pharmacist are confined to that authorized branch.
Only the Owner administers the supplier directory. A Pharmacist can create a supplier from the purchase flow in an assigned branch during an authorized shift.
- **FR-PUR-005** Authorized read access to historical supplier UBL. New supplier XML submission, review and conversion have been retired.
- **FR-PUR-006 P2** Evaluate SIRE/SUNAT purchase prefill only after real technical validation.

### POS & payments

**Commercial PEN precision.** New retail, wholesale and presentation prices, payments, cash opening amounts, counted cash and cash transfers use cents. Money entry accepts integers and one or two decimal digits, with a decimal point or an unambiguous local decimal comma. The amount applied to a sale excludes cash change. An optional tender amount calculates change independently of the persisted payment.

For a new sale, multiply quantity by the applicable price in exact arithmetic, using the exact base conversion when the price is per base unit. Round each extended line once to two decimals, with midpoint ties to the nearest even cent. The sale total is the exact sum of these rounded lines. Payments must equal that sum. The amount for one derived presentation uses the same rule. Quantity conversion, costs, weighted averages, percentages and commission calculations retain their existing internal precision. Monetary discounts have no current POS write contract.

Catalog prices stored with fractions of a cent remain readable at their original precision. New sales block the affected price until an Owner sets an explicit replacement through the existing price editor. Confirmed sales, payments, reversals, tickets and historical reports retain their stored amounts. Drafts that use the old precision require a fresh review of their lines before confirmation. Previously queued offline envelopes keep their original calculation and hash. New envelopes specify the cents policy. Cash close rounds the expected ledger balance once to the nearest even cent and records the exact balance and any rounding adjustment in the original close audit. Previously closed sessions retain their original snapshots.
- **FR-POS-001 P0** POS usable keyboard/mouse/touch/mobile with shallow main flow.
- **FR-POS-002 P0** Search name/active ingredient/brand-lab/internal code/barcode.
- **FR-POS-003 P0** Accent/typo tolerant search.
- **FR-POS-004 P0** Sell base unit/blister/package/other configured presentation with exact base deduction.
- **FR-POS-005 P0** Cash/Yape/Plin/card/transfer methods.
- **FR-POS-006 P0** Mixed payments.
- **FR-POS-007 P0** Yape/Plin operation number not mandatory in MVP.
- **FR-POS-008 P0** Internal printable ticket or no-print sale.
- **FR-POS-009 P0** Sale linked to seller and cash session.
- **FR-POS-010 P0** Permissioned void/cancel with stock/payment reversal and audit.

### Cash
- **FR-CASH-001 P0** Open cash with initial amount; required session before sale when policy requires.
- **FR-CASH-002 P0** Close with count vs expected and difference/time.
- **FR-CASH-003 P0** Totals by payment method.
- **FR-CASH-004 P0** Linked/audited cash-change loan between branches/cash desks.
- **FR-CASH-005 P0** Owner sees active cash sessions.
- **FR-CASH-006** Read-only closure directory for the selected authorized branch. Owners see that branch, and other authorized roles see only their current membership. Filter by Lima closure dates (default 30 calendar days, at most 90), page in descending closure time and ID, and open the existing reconciliation by ID.

### Transfers
- **FR-TRF-001..006 P0** Request, origin approval, batch-preserving dispatch, destination receipt, full state history, server stock validation at dispatch.

### Commissions
- **FR-COM-001..004 P0** Tenant switch, fixed/percentage product rules, seller attribution with compensation on void, owner report by employee/period.

### Reporting & notifications
- **FR-RPT-001..005 P0** Period dashboard; sales dimensions; critical/expiring stock and capital; top/low rotation; Excel/PDF export respecting filters.
- **FR-RPT-006..008 P1** Replenishment/risk analytics, internal notification center, Web Push.

### Audit
- **FR-AUD-001..003 P0** Append-only normal-user audit for sensitive actions; actor/UTC/tenant/action/entity/before-after; no tenant UI deletion.
- Owners read the commercial audit history from the Historial de actividad tab in Reportes. The prior workspace route resolves internally to that tab under the same authorization.

### Offline/sync
- **FR-OFF-001..005 P0** Cached PWA shell/branch data, UUID outbox sale, automatic sync, safe-operation restrictions, explicit stock-conflict reconciliation.

### Electronic documents
- **FR-CPE-001..005 P1** Provider adapter, boleta/factura state, persistent retry queue, series configuration, strict separation of internal ticket vs CPE.

## 5. Search rules
PostgreSQL-native initial search: `unaccent` + `pg_trgm` + GIN/indexes and normalized fields. Ranking preference: exact > prefix > similarity > active ingredient > brand/lab. If requested brand has no stock, show same structured equivalence key with branch stock; then other branches of same tenant if useful. No Elasticsearch in initial architecture.

## 6. Data invariants
Private operational entities include `tenant_id`. Important entities include: Tenant, License, LegalEntity, Branch, User, Membership, WorkSchedule, GlobalProduct, MedicineProfile, Category, BusinessProduct, ProductUnit, InventoryLot, StockMovement, Supplier, Purchase/PurchaseLine, CashSession, Sale/SaleLine/SalePayment, CommissionRule/Entry, Transfer/Line/Event, CashTransfer, InternalTicket, ElectronicDocument, Notification, AuditLog, SyncDevice/Event, ImportJob.

Use strict FKs. Cascade only for truly dependent lifecycle. Sales/payments/movements are reversed, not normally deleted.

## 7. MVP acceptance anchors
- **A1–A2** Superadmin can create tenant/license/owner; owner can create branches/employees/schedules without DB intervention.
- **A3–A7** Catalog/purchase/batches work; typo search works; equivalence appears; fractional units stay exact; FEFO is correct.
- **A8–A11** Mixed payment, cash close, transfer traceability and commission/reversal are correct.
- **A12–A13** Owner reporting works by branch/consolidated and exports.
- **A14** Offline sale sync is idempotent.
- **A15** Tenant isolation proven.
- **A16–A18** Adjustment audit, license suspension and controlled purge are proven.
- **A19–A20** Internal thermal ticket is distinct from CPE; app supports desktop/mobile via PWA.
