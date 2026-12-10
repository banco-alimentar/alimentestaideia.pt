# Payment and admin alerts specification

## Overview

Add durable administrator notifications for duplicate payment captures and internal server errors. Keep the donation's first confirmed payment as its canonical payment, but record every verified EasyPay capture and acknowledge it so EasyPay does not retry a payment the application has already recorded. Prevent Multibanco reminders after a payment has been recorded. Give admins a page to review, mark, and delete notifications and configure notification email delivery.

## User journeys

### Payment reconciliation

1. A donor completes a payment and the application records it as the donation's confirmed payment.
2. A second verified EasyPay capture arrives for that donation.
3. The application records the captured EasyPay payment, preserves the existing canonical payment and paid donation status, and returns a successful acknowledgement to EasyPay.
4. The application creates one durable duplicate-payment notification and emails the configured admin recipient if duplicate-payment email notifications are enabled.

### Admin notification management

1. An Admin or Manager opens the admin home page and can see whether unread notifications exist.
2. The admin opens the notification page, reviews notification details, marks each item read or unread, and deletes items.
3. The admin configures an email address and independently enables or disables email for Duplicate Payments and 500 Internal Server Error notifications.

### Internal server errors

1. A request results in an internal server error.
2. The application creates a durable notification with a request identifier and safe diagnostic context.
3. The application emails the configured recipient only when 500 error email notifications are enabled.

### Multibanco reminder suppression

Once an EasyPay payment has been recorded as successful for a donation, scheduled or page-triggered Multibanco reminder emails must not be sent for that donation.

## Functional requirements

- When a PayPal completion is accepted, the donation must be persisted as paid with the completed PayPal payment linked as its confirmed payment.
- A verified EasyPay capture for a donation already confirmed through another payment must be persisted as a separate completed payment. It must not replace the existing confirmed payment or change the donation away from paid.
- EasyPay must receive a successful acknowledgement after the capture is durably recorded, including for duplicate captures. Webhook retries must not create duplicate admin notifications or duplicate payments.
- Create an admin notification whenever the application confirms that a donation has more than one successful payment. Notification creation must be idempotent per duplicate payment.
- Create an admin notification for each request that results in an HTTP 500 response, including unhandled exceptions and server-generated 500 responses. Notification/email processing failures must not recursively generate notifications.
- Do not send a Multibanco reminder when the donation has a recorded successful EasyPay payment. Check eligibility both when selecting reminder candidates and immediately before issuing the reminder request.
- The admin notification list must show created time, type, title, safe detail, read state, and associated donation/payment links when available.
- Admins must be able to mark an individual notification read or unread and delete it.
- The admin home page must show an unread indicator and link to the notification page.
- The admin notification settings page must accept a validated recipient email address and independently enable or disable email for Duplicate Payments and 500 Internal Server Error notifications.
- Notification email delivery is off until explicitly enabled. A missing or invalid recipient prevents delivery and is reported through telemetry while the in-app notification remains available.

## Non-functional requirements

- Store notifications and settings in the tenant's application database.
- Restrict notification pages and mutation handlers to the existing AdminArea policy (Admin and Manager roles).
- Do not include donor personal information, secrets, payment tokens, or webhook payloads in notification text or email. Use request IDs and internal record IDs for investigation.
- Persist notification records before attempting email delivery. Email failures must not cause webhook rejection after a payment was recorded.
- Keep payment completion idempotent and preserve the existing concurrency safeguards.

## Out of scope

- Refunding or otherwise altering existing production payments.
- Automatically reconciling historical donations in production.
- Sending notifications to additional recipients or channels beyond the configured email address and admin page.

## Acceptance criteria

- A successful PayPal callback leaves the donation's status as paid and its PayPal payment as the confirmed payment.
- A second verified EasyPay capture is stored and acknowledged successfully; the original confirmed payment remains unchanged.
- Reprocessing the same EasyPay notification does not duplicate its payment record or duplicate-payment notification.
- No Multibanco reminder is sent when an EasyPay payment is recorded before the reminder request is issued.
- Admins can view, read/unread, and delete notifications and configure email and per-type email toggles.
- The admin home page indicates unread notifications and links to the notification page.
- An HTTP 500 creates an in-app notification; configured email is sent only when its type toggle is enabled.
- The two notification types can be enabled or disabled independently.
