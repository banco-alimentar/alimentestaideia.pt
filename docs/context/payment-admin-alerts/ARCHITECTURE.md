# Payment and admin alerts architecture

## Boundaries

- Keep tenant data in the existing tenant-scoped `ApplicationDbContext`.
- Add a separate admin notification model and service. Do not repurpose `PaymentNotifications`, which audits donor-facing payment emails and has delivery-claim semantics.
- Keep payment-provider validation and payment persistence in the existing EasyPay webhook and repository flow. A verified capture must be recorded before the webhook responds successfully.
- Keep admin email settings in the tenant database so each tenant can use its own recipient and preferences.

## Payment completion

- Preserve the current invariant that `Donation.ConfirmedPayment` identifies the canonical payment and a second payment never replaces it.
- When a verified provider capture belongs to a donation already paid through a different payment, validate the provider amount and payment identity, persist the candidate EasyPay payment's provider ID, values, successful status, and completion time, then return an acknowledged result.
- Do not use a generic failure result or throw a provider-facing 500 after a valid duplicate capture has been saved.
- Report duplicate completion to the web/API layer so it can create an idempotent admin notification and send email according to the per-tenant preference. Do not send the donor's first-payment receipt again for a duplicate payment.
- Ensure PayPal's successful capture path persists the payment row and paid donation state in the same unit of work. Keep concurrency retries/reloads and the existing confirmed-payment guard.

## Notification persistence and delivery

- Add an `AdminNotification` entity with notification type, created UTC time, title/detail, read state, optional donation/payment IDs, a safe request identifier, and a unique idempotency key.
- Add indexes for unread queries and the unique idempotency key. Use a migration and update the EF model snapshot.
- Add an `AdminNotificationService` in the web layer. It owns idempotent creation and email dispatch and uses the existing `IMail` service.
- Store settings as tenant configuration entries: recipient address, duplicate-payment email enabled, and 500-error email enabled. Default both flags to disabled.
- Persist notification records before attempting email. Catch email failures, report them to Application Insights, and preserve the in-app notification.

## HTTP 500 handling

- Add middleware after tenant resolution that records server-generated HTTP 500 outcomes and unhandled exceptions once per request.
- Include only request ID, normalized path, and exception type in the notification. Omit query strings, request bodies, raw exception messages, and secrets.
- Ensure the notification/email path cannot throw back into the request pipeline or recursively produce another alert.

## Admin UI and authorization

- Add admin notification list and settings Razor Pages under `Areas/Admin/Pages/Notifications`.
- Use existing Razor Page authorization conventions so only Admin and Manager roles can access these pages and handlers.
- Add read/unread and delete POST handlers protected by antiforgery validation and scoped to the current tenant database.
- Add unread count to the existing admin home page model and a visible link/badge to the notification page.
- Add localized UI strings to the existing admin resource files for Portuguese, English, Spanish, and French.

## Multibanco reminders

- Keep `DonationPaymentCompletion.IsAwaitingMultiBankPayment` as the shared eligibility rule and extend it only if current successful-payment state is not represented by the candidate Multibanco row.
- Filter candidates in `PaymentNotificationRepository` and perform a final refreshed eligibility check in `MultiBancoPaymentNotificationFunction` immediately before the outbound reminder request.

## Operational records

- Add a migration for the notification table and indexes; preserve ordered migrations.
- Record the implementation decision in `CHANGELOG.md` under `Unreleased` with context, alternatives, decision, and rollout steps.
- Do not run live data corrections or mutate production records as part of this feature.
