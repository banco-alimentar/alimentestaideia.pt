# Referrals report architecture

- Extend the existing static report snapshot and HTML generator. Do not add a separate reporting runtime or database schema.
- Read referrals, their associated donations, and referral link-open events from the existing tenant `ApplicationDbContext` in `DonationReportRepository.BuildSnapshotAsync`.
- Keep aggregation in the repository/report model layer and pass a purpose-built referral section on `DonationReportSnapshot` to the HTML generator.
- Treat paid referral donations as generated revenue. Keep all attributed donation count distinct from paid donation count where useful.
- Aggregate link-open events across referrals by UTC date. The current model records a combined link/QR event and does not identify source type.
- Generate the page with the same `WrapPage` navigation and chart conventions as other analytics pages. Add the page to `GenerateAllPages` and update existing generator tests.
- Keep referral names and codes out of the reporting projection and generated page; show the internal referral ID as the only identifier.
- No schema or migration change is needed. Preserve the existing referral owner/admin access rules; this feature is the existing tenant analytics report.
