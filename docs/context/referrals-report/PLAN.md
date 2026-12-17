# Referrals report implementation plan

1. [x] Add referral report snapshot models for summary values, per-referral rows, and UTC daily open counts.
   - [x] The model carries total/active/inactive referral counts, all and paid donation counts, paid amount, and per-referral opens/donations/amount.
2. [x] Populate the models in `DonationReportRepository.BuildSnapshotAsync` using no-tracking queries and existing `Referrals`, `Donations`, and `ReferralLinkOpens` data.
   - [x] Empty/no-open referrals produce zero-valued metrics and an empty chart series.
3. [x] Generate `referrals.html` with KPI cards, the all-referrals link/QR open evolution chart, and a referral performance table identified by internal ID only; add navigation and page registration.
   - [x] Verify the page is generated and contains the requested labels and chart.
4. [x] Update report generator and repository tests for page placement and aggregation behavior.
   - [x] Repository tests: 302 passed. Function tests: 52 passed.

Dependency order: 1 → 2 → 3 → 4.
