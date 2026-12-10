# Payment and admin alerts implementation plan

## Status

Implementation and source review are complete. The first full build reported ten web-project errors; those diagnostics have been addressed. A follow-up build in the agent session produced no output, and cancellation exit was not confirmed. Tests were not run.

## Tasks

### 1. [x] Add durable admin notification data

- Add `AdminNotification` and notification-type models in the model project.
- Add the `DbSet`, EF configuration, unique idempotency index, and migration/snapshot changes.
- Store recipient and per-type email preferences in tenant `Configuration` entries with safe disabled defaults.
- Verify: model and migration represent tenant-scoped notifications and settings without changing donor payment-email audit records.

### 2. [x] Add notification service and email delivery

- Add a web-layer service for idempotent notification creation, read/unread/delete operations, settings access, and configured email delivery through `IMail`.
- Persist before sending. Record email failure in telemetry without losing the notification or failing the originating payment/error response.
- Verify: each notification idempotency key can create at most one row and email is controlled independently by type.

### 3. [x] Correct payment completion and duplicate EasyPay handling

- Trace PayPal completed-capture and EasyPay generic/payment notification paths.
- Ensure successful PayPal capture commits both the completed payment and paid donation state.
- On a verified EasyPay capture for an already-paid donation, validate the capture, persist the second payment, preserve the original `ConfirmedPayment`, and return successful webhook acknowledgement after persistence.
- Trigger one duplicate-payment admin notification per second successful payment. Do not resend a donor receipt for the duplicate.
- Verify: duplicate callback retry is idempotent and the original confirmed payment/status remain stable.

### 4. [x] Suppress stale Multibanco reminders

- Ensure the repository candidate query excludes donations with a recorded successful EasyPay payment.
- Refresh the donation/payment state and recheck eligibility immediately before the scheduled reminder HTTP request.
- Verify: a capture recorded after candidate selection but before dispatch suppresses the reminder.

### 5. [x] Capture internal server errors

- Add request-scoped 500/error notification handling after tenant resolution.
- Create one notification per 500 response/request, with safe request ID/path/exception type only.
- Send email only when the 500 notification toggle and valid recipient are configured. Guard alert processing against recursive failure.
- Verify: handled exception and explicit 500 each create one notification; email toggle behavior is independent of duplicate-payment email.

### 6. [x] Build admin notification pages and dashboard entry

- Add a paginated admin notification page with read/unread controls, deletion, and settings form.
- Add unread count/indicator and page link to admin home.
- Add localized text to supported admin resource files.
- Verify: all admin handlers are protected by the existing AdminArea policy, validate email input, and mutate only current-tenant records.

### 7. [~] Record rollout and review the result

- Add the required `CHANGELOG.md` entry with migration order and settings defaults.
- Review migration ordering, webhook acknowledgement semantics, concurrent duplicate callbacks, error recursion, and email privacy.
- Tests were not run because they were not requested, per repository collaboration instructions.
- The source review and all ten reported build fixes are complete. The follow-up web build remained silent, so compile validation is still pending. Tests were not run.

## Dependency graph

```text
1 ──> 2 ──> 3
       ├──> 5
       └──> 6
3 ──> 4
1, 2, 3, 4, 5, 6 ──> 7
```

## Decisions requiring review

- Both email notification types default to disabled until an admin configures the recipient and enables them.
- An EasyPay duplicate capture is acknowledged only after its payment record is durably saved. If persistence fails, return a failure so EasyPay can retry.
- Admin notifications are tenant-scoped; the configured email recipient and toggles are also tenant-scoped.
- Notifications avoid donor personal data and payment credentials; they include internal donation/payment IDs and a request identifier for investigation.
