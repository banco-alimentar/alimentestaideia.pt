// -----------------------------------------------------------------------
// <copyright file="DonationReportHtmlGenerator.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.Reporting
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Reflection;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport;

    /// <summary>
    /// Generates static HTML pages for donation analytics.
    /// </summary>
    public static class DonationReportHtmlGenerator
    {
        private const string BrandColor = "#0068C3";
        private static readonly CultureInfo PtCulture = CultureInfo.GetCultureInfo("pt-PT");
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        private static string embeddedFilterJson = "{}";

        /// <summary>
        /// Builds all report pages from a snapshot.
        /// </summary>
        /// <param name="snapshot">Analytics snapshot.</param>
        /// <param name="siteTitle">Public site title.</param>
        /// <returns>Relative path to HTML content map.</returns>
        public static IReadOnlyDictionary<string, string> GenerateAllPages(DonationReportSnapshot snapshot, string siteTitle)
        {
            embeddedFilterJson = SerializeFilterPayload(snapshot.Filters);

            Dictionary<string, string> pages = new Dictionary<string, string>
            {
                ["styles.css"] = BuildStylesheet(),
                ["report-data.json"] = embeddedFilterJson,
                ["report-filters.js"] = BuildReportFiltersScript(),
                ["index.html"] = BuildIndexPage(snapshot, siteTitle),
                ["campaigns.html"] = BuildCampaignsPage(snapshot, siteTitle),
                ["campaign-evolution.html"] = BuildCampaignEvolutionPage(snapshot, siteTitle),
                ["official-period-evolution.html"] = BuildOfficialPeriodEvolutionPage(snapshot, siteTitle),
                ["food-banks.html"] = BuildFoodBanksPage(snapshot, siteTitle),
                ["donors.html"] = BuildDonorsPage(snapshot, siteTitle),
                ["products.html"] = BuildProductsPage(snapshot, siteTitle),
                ["payments.html"] = BuildPaymentsPage(snapshot, siteTitle),
                ["timing.html"] = BuildTimingPage(snapshot, siteTitle),
                ["cross-analysis.html"] = BuildCrossAnalysisPage(snapshot, siteTitle),
                ["subscriptions.html"] = BuildSubscriptionsPage(snapshot, siteTitle),
                ["referrals.html"] = BuildReferralsPage(snapshot, siteTitle),
                ["subscription-list.html"] = BuildSubscriptionListPage(snapshot, siteTitle),
                ["user-logins.html"] = BuildUserLoginsPage(snapshot, siteTitle),
            };

            return pages;
        }

        private static string SerializeFilterPayload(DonationReportFilterPayload filters)
        {
            if (filters == null)
            {
                return "{}";
            }

            return JsonSerializer.Serialize(filters, JsonOptions);
        }

        private static string BuildIndexPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportSummary s = snapshot.Summary;
            string dailyLabels = JsonSerializer.Serialize(snapshot.DailyTrend.Select(d => d.Date.ToString("dd/MM", PtCulture)), JsonOptions);
            string dailyAmounts = JsonSerializer.Serialize(snapshot.DailyTrend.Select(d => Math.Round(d.PaidAmount, 2)), JsonOptions);
            string statusLabels = JsonSerializer.Serialize(snapshot.PaymentStatuses.Select(p => p.StatusLabel), JsonOptions);
            string statusCounts = JsonSerializer.Serialize(snapshot.PaymentStatuses.Select(p => p.Count), JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"hero\">");
            body.AppendLine($"<h1 id=\"reportTitle\">Desempenho da campanha</h1>");
            body.AppendLine($"<p class=\"subtitle\" id=\"reportSubtitle\">{WebUtility.HtmlEncode(snapshot.CampaignLabel)}</p>");
            body.AppendLine($"<p class=\"meta\" id=\"reportMeta\">Período: {FormatDate(snapshot.PeriodStart)} – {FormatDate(snapshot.PeriodEnd)} · Atualizado {FormatDateTime(snapshot.GeneratedAtUtc)} UTC</p>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"kpi-grid\" id=\"kpiGrid\">");
            body.Append(KpiCard("Total doado", FormatCurrency(s.TotalPaidAmount), "Receita confirmada no período"));
            body.Append(KpiCard("Doações concretizadas", s.PaidDonationCount.ToString(PtCulture), $"Doação média {FormatCurrency(s.AveragePaidAmount)}"));
            body.Append(KpiCard("Taxa de conversão", FormatPercent(s.PaymentConversionPercent), $"{s.PendingDonationCount} pendentes · {s.FailedDonationCount} com erro"));
            body.Append(KpiCard("Unidades de produto", s.TotalProductUnits.ToString("N0", PtCulture), $"Valor catálogo {FormatCurrency(s.TotalProductValue)}"));
            body.Append(KpiCard("Bancos alimentares", s.ActiveFoodBankCount.ToString(PtCulture), "Com doações confirmadas"));
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"chart-row\">");
            body.AppendLine("<div class=\"card chart-card\"><h2>Evolução diária (€ doados)</h2><canvas id=\"dailyChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Funil de pagamento</h2><canvas id=\"statusChart\"></canvas></div>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"card\">");
            body.AppendLine("<h2>Destaques para gestão</h2><ul class=\"insights\">");
            body.AppendLine(BuildInsightItems(snapshot));
            body.AppendLine("</ul></section>");

            string script = $@"
<script>
const dailyChart = new Chart(document.getElementById('dailyChart'), {{
  type: 'line',
  data: {{ labels: {dailyLabels}, datasets: [{{ label: '€ doados', data: {dailyAmounts}, borderColor: '{BrandColor}', backgroundColor: 'rgba(0,104,195,0.12)', fill: true, tension: 0.25 }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
const statusChart = new Chart(document.getElementById('statusChart'), {{
  type: 'doughnut',
  data: {{ labels: {statusLabels}, datasets: [{{ data: {statusCounts}, backgroundColor: ['#2e7d32','#fbc02d','{BrandColor}','#616161'] }}] }},
  options: {{ responsive: true }}
}});
</script>";

            return WrapPage(siteTitle, "index.html", "Painel executivo", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildCampaignsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportCampaignComparison comparison = snapshot.Filters?.Comparison ?? new DonationReportCampaignComparison();
            IList<int> includedCampaignIndexes = comparison.CampaignLabels
                .Select((label, index) => new { label, index })
                .Where(item => !IsDefaultCampaignLabel(item.label))
                .Select(item => item.index)
                .ToList();
            string labels = JsonSerializer.Serialize(
                includedCampaignIndexes.Select(index => comparison.CampaignLabels[index]).ToList(),
                JsonOptions);
            string periodoOficialAmounts = JsonSerializer.Serialize(
                GetCampaignValues(comparison.CampaignTotalsPeriodoOficial, includedCampaignIndexes)
                    .Select(v => Math.Round(v, 2)),
                JsonOptions);
            string foraPeriodoAmounts = JsonSerializer.Serialize(
                GetCampaignValues(comparison.CampaignTotalsForaPeriodoOficial, includedCampaignIndexes)
                    .Select(v => Math.Round(v, 2)),
                JsonOptions);
            string campaignsPageFilterJson = BuildCampaignsPageFilterJson(snapshot.Filters);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Por campanha</h1><p>Análise histórica de todas as campanhas registadas.</p></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Total angariado por campanha (€)</h2><canvas id=\"campaignChart\"></canvas></section>");
            body.AppendLine("<section class=\"card\"><table><thead><tr><th>Campanha</th><th>Doado (€)</th><th>Doações</th><th>Pendentes</th><th>Doação média</th><th>Mediana</th><th>Doadores</th><th>Conversão</th></tr></thead><tbody id=\"campaignTableBody\">");
            foreach (DonationReportCampaignRow row in snapshot.Campaigns.Where(row => !IsDefaultCampaignLabel(row.CampaignName)))
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.CampaignName)}</td><td>{FormatCurrency(row.PaidAmount)}</td><td>{row.PaidCount}</td><td>{row.PendingCount}</td><td>{FormatCurrency(row.AveragePaidAmount)}</td><td>{FormatCurrency(row.MedianPaidAmount)}</td><td>{row.DistinctDonorCount:N0}</td><td>{FormatPercent(row.ConversionPercent)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('campaignChart'), {{
  type: 'bar',
  data: {{
    labels: {labels},
    datasets: [
      {{ label: 'Período oficial', data: {periodoOficialAmounts}, backgroundColor: '{BrandColor}' }},
      {{ label: 'Fora do período oficial', data: {foraPeriodoAmounts}, backgroundColor: '#002B51' }}
    ]
  }},
  options: {{
    indexAxis: 'y',
    responsive: true,
    interaction: {{ mode: 'index', intersect: false }},
    scales: {{
      x: {{ stacked: true }},
      y: {{ stacked: true }}
    }}
  }}
}});
</script>";

            return WrapPage(
                siteTitle,
                "campaigns.html",
                "Campanhas",
                body.ToString(),
                script,
                snapshot.GeneratedAtUtc,
                filterJson: campaignsPageFilterJson);
        }

        private static string BuildCampaignsPageFilterJson(DonationReportFilterPayload filters)
        {
            if (filters == null)
            {
                return "{}";
            }

            JsonNode parsedPayload = JsonNode.Parse(SerializeFilterPayload(filters));
            if (parsedPayload is not JsonObject payload)
            {
                return "{}";
            }

            RemoveDefaultCampaignEntries(payload, "options");
            RemoveDefaultCampaignEntries(payload, "campaigns");
            RemoveDefaultCampaignEntries(payload, "campaignsPeriodoOficial");
            RemoveDefaultCampaignEntries(payload, "campaignsForaPeriodoOficial");
            RemoveDefaultCampaignComparisonValues(payload, "comparison");
            RemoveDefaultCampaignComparisonValues(payload, "comparisonPeriodoOficial");
            RemoveDefaultCampaignComparisonValues(payload, "comparisonForaPeriodoOficial");

            return payload.ToJsonString(JsonOptions);
        }

        private static void RemoveDefaultCampaignEntries(JsonObject payload, string propertyName)
        {
            if (payload[propertyName] is not JsonArray entries)
            {
                return;
            }

            for (int index = entries.Count - 1; index >= 0; index--)
            {
                if (entries[index] is not JsonObject entry)
                {
                    continue;
                }

                string label = GetJsonString(entry["campaignName"] ?? entry["label"]);
                if (IsDefaultCampaignLabel(label))
                {
                    entries.RemoveAt(index);
                }
            }
        }

        private static void RemoveDefaultCampaignComparisonValues(JsonObject payload, string propertyName)
        {
            if (payload[propertyName] is not JsonObject comparison
                || comparison["campaignLabels"] is not JsonArray labels)
            {
                return;
            }

            int originalLabelCount = labels.Count;
            List<int> defaultIndexes = labels
                .Select((label, index) => new { label, index })
                .Where(item => IsDefaultCampaignLabel(GetJsonString(item.label)))
                .Select(item => item.index)
                .ToList();

            if (defaultIndexes.Count == 0)
            {
                return;
            }

            foreach (KeyValuePair<string, JsonNode> property in comparison.ToList())
            {
                if (property.Key == "campaignLabels")
                {
                    continue;
                }

                if (property.Value is JsonArray values && values.Count == originalLabelCount)
                {
                    RemoveIndexes(values, defaultIndexes);
                }
                else if (property.Value is JsonArray series)
                {
                    foreach (JsonNode item in series)
                    {
                        if (item is JsonObject seriesItem
                            && seriesItem["values"] is JsonArray seriesValues
                            && seriesValues.Count == originalLabelCount)
                        {
                            RemoveIndexes(seriesValues, defaultIndexes);
                        }
                    }
                }
            }

            RemoveIndexes(labels, defaultIndexes);
        }

        private static void RemoveIndexes(JsonArray values, IList<int> indexes)
        {
            foreach (int index in indexes.OrderByDescending(index => index))
            {
                values.RemoveAt(index);
            }
        }

        private static string GetJsonString(JsonNode node)
        {
            return node is JsonValue value && value.TryGetValue<string>(out string result)
                ? result
                : null;
        }

        private static IList<double> GetCampaignValues(IList<double> values, IList<int> includedIndexes)
        {
            if (values == null)
            {
                return new List<double>();
            }

            return includedIndexes
                .Where(index => index < values.Count)
                .Select(index => values[index])
                .ToList();
        }

        private static bool IsDefaultCampaignLabel(string label)
        {
            return string.Equals(label, "default", StringComparison.OrdinalIgnoreCase)
                || (label?.Contains("(default)", StringComparison.OrdinalIgnoreCase) ?? false);
        }

        private static string BuildCampaignEvolutionPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportCampaignComparison comparison = snapshot.Filters?.Comparison ?? new DonationReportCampaignComparison();
            string campaignLabels = JsonSerializer.Serialize(comparison.CampaignLabels, JsonOptions);
            string campaignTotals = JsonSerializer.Serialize(comparison.CampaignTotals.Select(v => Math.Round(v, 2)), JsonOptions);
            string campaignTotalsPeriodoOficial = JsonSerializer.Serialize(
                comparison.CampaignTotalsPeriodoOficial.Select(v => Math.Round(v, 2)),
                JsonOptions);
            string campaignTotalsForaPeriodoOficial = JsonSerializer.Serialize(
                comparison.CampaignTotalsForaPeriodoOficial.Select(v => Math.Round(v, 2)),
                JsonOptions);
            string campaignAverages = JsonSerializer.Serialize(comparison.CampaignAverageDonations.Select(v => Math.Round(v, 2)), JsonOptions);
            string campaignMedians = JsonSerializer.Serialize(comparison.CampaignMedianDonations.Select(v => Math.Round(v, 2)), JsonOptions);
            string campaignMaximums = JsonSerializer.Serialize(comparison.CampaignMaxDonations.Select(v => Math.Round(v, 2)), JsonOptions);
            string campaignMinimums = JsonSerializer.Serialize(comparison.CampaignMinDonations.Select(v => Math.Round(v, 2)), JsonOptions);

            var topBanks = comparison.FoodBankAmountSeries.Take(8).ToList();
            string bankDatasets = BuildEvolutionDatasetsJson(topBanks, comparison.CampaignLabels);

            var topProducts = comparison.ProductUnitSeries.Take(8).ToList();
            string productDatasets = BuildEvolutionDatasetsJson(topProducts, comparison.CampaignLabels);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Evolução entre campanhas</h1>");
            body.AppendLine("<p>Comparação histórica do total angariado, subscrições, doações, bancos alimentares e produtos ao longo das campanhas.</p></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Total angariado por campanha (€)</h2><canvas id=\"campaignTotalsChart\"></canvas></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Total angariado por campanha — período oficial vs fora (€)</h2><canvas id=\"campaignPeriodoTotalsChart\"></canvas></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Valor da doação por campanha (€)</h2><p>Média, mediana e mínimo entre doações concretizadas.</p><canvas id=\"donationStatsChart\"></canvas></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Máximo por campanha (€)</h2><p>Maior doação paga em cada campanha.</p><canvas id=\"donationMaxChart\"></canvas></section>");
            body.AppendLine("<section class=\"card\"><h2>Detalhe por campanha (€ por doação paga)</h2><table><thead><tr><th>Campanha</th><th>Média</th><th>Mediana</th><th>Máximo</th><th>Mínimo</th></tr></thead><tbody>");
            for (int i = 0; i < comparison.CampaignLabels.Count; i++)
            {
                string label = comparison.CampaignLabels[i];
                double average = i < comparison.CampaignAverageDonations.Count ? comparison.CampaignAverageDonations[i] : 0;
                double median = i < comparison.CampaignMedianDonations.Count ? comparison.CampaignMedianDonations[i] : 0;
                double maximum = i < comparison.CampaignMaxDonations.Count ? comparison.CampaignMaxDonations[i] : 0;
                double minimum = i < comparison.CampaignMinDonations.Count ? comparison.CampaignMinDonations[i] : 0;
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(label)}</td><td>{FormatCurrency(average)}</td><td>{FormatCurrency(median)}</td><td>{FormatCurrency(maximum)}</td><td>{FormatCurrency(minimum)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Top bancos alimentares — evolução (€ doados)</h2><canvas id=\"bankEvolutionChart\"></canvas></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Top produtos — evolução (unidades)</h2><canvas id=\"productEvolutionChart\"></canvas></section>");
            string script = $@"
<script>
const campaignLabels = {campaignLabels};
new Chart(document.getElementById('campaignTotalsChart'), {{
  type: 'bar',
  data: {{ labels: campaignLabels, datasets: [{{ label: 'Total doado (€)', data: {campaignTotals}, backgroundColor: '{BrandColor}' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('campaignPeriodoTotalsChart'), {{
  type: 'bar',
  data: {{
    labels: campaignLabels,
    datasets: [
      {{ label: 'Período oficial', data: {campaignTotalsPeriodoOficial}, backgroundColor: '{BrandColor}' }},
      {{ label: 'Fora do período oficial', data: {campaignTotalsForaPeriodoOficial}, backgroundColor: '#002B51' }}
    ]
  }},
  options: {{ responsive: true, interaction: {{ mode: 'index', intersect: false }} }}
}});
new Chart(document.getElementById('donationStatsChart'), {{
  type: 'line',
  data: {{
    labels: campaignLabels,
    datasets: [
      {{ label: 'Média', data: {campaignAverages}, borderColor: '{BrandColor}', backgroundColor: '{BrandColor}', tension: 0.2 }},
      {{ label: 'Mediana', data: {campaignMedians}, borderColor: '#002B51', backgroundColor: '#002B51', tension: 0.2 }},
      {{ label: 'Mínimo', data: {campaignMinimums}, borderColor: '#ef6c00', backgroundColor: '#ef6c00', tension: 0.2 }}
    ]
  }},
  options: {{ responsive: true, interaction: {{ mode: 'index', intersect: false }} }}
}});
new Chart(document.getElementById('donationMaxChart'), {{
  type: 'line',
  data: {{
    labels: campaignLabels,
    datasets: [
      {{ label: 'Máximo', data: {campaignMaximums}, borderColor: '#2e7d32', backgroundColor: '#2e7d32', tension: 0.2 }}
    ]
  }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('bankEvolutionChart'), {{
  type: 'line',
  data: {{ labels: campaignLabels, datasets: {bankDatasets} }},
  options: {{ responsive: true, interaction: {{ mode: 'index', intersect: false }} }}
}});
new Chart(document.getElementById('productEvolutionChart'), {{
  type: 'line',
  data: {{ labels: campaignLabels, datasets: {productDatasets} }},
  options: {{ responsive: true, interaction: {{ mode: 'index', intersect: false }} }}
}});
</script>";

            return WrapPage(siteTitle, "campaign-evolution.html", "Evolução", body.ToString(), script, snapshot.GeneratedAtUtc, showCampaignFilter: false, showPeriodoOficialFilter: true);
        }

        private static string BuildOfficialPeriodEvolutionPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            IList<DonationReportOfficialPeriodDailySeries> series = snapshot.OfficialPeriodDailyEvolution
                ?? new List<DonationReportOfficialPeriodDailySeries>();
            int maximumDayCount = series.Select(item => item.OfficialDayCount).DefaultIfEmpty().Max();
            string dayLabels = JsonSerializer.Serialize(
                Enumerable.Range(1, maximumDayCount).Select(day => $"Dia {day}"),
                JsonOptions);
            string colorsJson = JsonSerializer.Serialize(
                new[] { "#0068C3", "#00866A", "#E67E22", "#8E44AD", "#D64550", "#159A9C", "#6B7280", "#C0392B" },
                JsonOptions);
            string countDatasets = JsonSerializer.Serialize(
                series.Select(item => new { label = item.CampaignLabel, data = item.DonationCounts }),
                JsonOptions);
            string amountDatasets = JsonSerializer.Serialize(
                series.Select(item => new
                {
                    label = item.CampaignLabel,
                    data = item.DonationAmounts.Select(amount => Math.Round(amount, 2)),
                }),
                JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"hero\"><h1>Evolução diária no período oficial</h1><p class=\"subtitle\">Compare cada campanha a partir do seu próprio primeiro dia oficial.</p><p class=\"meta\">São consideradas doações pagas registadas no período oficial da respetiva campanha. Dias sem doações aparecem com valor zero.</p></section>");
            if (series.Count == 0)
            {
                body.AppendLine("<section class=\"card\"><p>Não existem campanhas com período oficial definido para comparar.</p></section>");
            }
            else
            {
                body.AppendLine("<section class=\"card chart-card\"><h2>Número de doações por dia oficial</h2><p>Dia 1 corresponde ao início do período oficial de cada campanha.</p><canvas id=\"officialPeriodDonationCountChart\" role=\"img\" aria-label=\"Número de doações pagas por dia oficial, por campanha\"></canvas></section>");
                body.AppendLine("<section class=\"card chart-card\"><h2>Montante doado por dia oficial (€)</h2><p>O eixo compara o mesmo número de dia, mesmo quando as campanhas têm durações diferentes.</p><canvas id=\"officialPeriodDonationAmountChart\" role=\"img\" aria-label=\"Montante de doações pagas por dia oficial, por campanha\"></canvas></section>");
            }

            string script = series.Count == 0
                ? string.Empty
                : $@"
<script>
const officialDayLabels = {dayLabels};
const officialCampaignColors = {colorsJson};
const officialCountDatasets = {countDatasets}.map((dataset, index) => ({{
  ...dataset,
  borderColor: officialCampaignColors[index % officialCampaignColors.length],
  backgroundColor: officialCampaignColors[index % officialCampaignColors.length],
  tension: 0.2,
  pointRadius: 3
}}));
const officialAmountDatasets = {amountDatasets}.map((dataset, index) => ({{
  ...dataset,
  borderColor: officialCampaignColors[index % officialCampaignColors.length],
  backgroundColor: officialCampaignColors[index % officialCampaignColors.length],
  tension: 0.2,
  pointRadius: 3
}}));
new Chart(document.getElementById('officialPeriodDonationCountChart'), {{
  type: 'line',
  data: {{ labels: officialDayLabels, datasets: officialCountDatasets }},
  options: {{ responsive: true, interaction: {{ mode: 'index', intersect: false }}, scales: {{ y: {{ beginAtZero: true, ticks: {{ precision: 0 }} }} }} }}
}});
new Chart(document.getElementById('officialPeriodDonationAmountChart'), {{
  type: 'line',
  data: {{ labels: officialDayLabels, datasets: officialAmountDatasets }},
  options: {{ responsive: true, interaction: {{ mode: 'index', intersect: false }}, scales: {{ y: {{ beginAtZero: true }} }} }}
}});
</script>";

            return WrapPage(
                siteTitle,
                "official-period-evolution.html",
                "Evolução diária no período oficial",
                body.ToString(),
                script,
                snapshot.GeneratedAtUtc,
                showCampaignFilter: false,
                showPeriodoOficialFilter: false);
        }

        private static string BuildSubscriptionCountByStatusDatasetsJson(IList<DonationReportSeriesRow> series)
        {
            if (series == null || series.Count == 0)
            {
                return "[]";
            }

            Dictionary<string, string> colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Ativa"] = "#2e7d32",
                ["Captura"] = "#00838f",
                ["Criada"] = BrandColor,
                ["Inativa"] = "#616161",
                ["Erro"] = "#c62828",
            };

            List<object> datasets = new List<object>();
            foreach (DonationReportSeriesRow row in series)
            {
                string color = colors.TryGetValue(row.Label ?? string.Empty, out string mappedColor)
                    ? mappedColor
                    : BrandColor;
                datasets.Add(new
                {
                    label = row.Label,
                    data = row.Values,
                    backgroundColor = color,
                    borderColor = color,
                    stack = "subscriptions",
                    order = 1,
                });
            }

            return JsonSerializer.Serialize(datasets, JsonOptions);
        }

        private static string BuildDonationCountByStatusDatasetsJson(IList<DonationReportSeriesRow> series)
        {
            if (series == null || series.Count == 0)
            {
                return "[]";
            }

            Dictionary<string, string> colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Pago"] = "#2e7d32",
                ["Não pago"] = "#ef6c00",
                ["A aguardar pagamento"] = "#00838f",
                ["Erro de pagamento"] = "#c62828",
            };

            List<object> datasets = new List<object>();
            foreach (DonationReportSeriesRow row in series)
            {
                string color = colors.TryGetValue(row.Label ?? string.Empty, out string mappedColor)
                    ? mappedColor
                    : BrandColor;
                datasets.Add(new
                {
                    label = row.Label,
                    data = row.Values,
                    backgroundColor = color,
                    borderColor = color,
                    stack = "donations",
                    order = 1,
                });
            }

            return JsonSerializer.Serialize(datasets, JsonOptions);
        }

        private static string BuildEvolutionDatasetsJson(IList<DonationReportSeriesRow> series, IList<string> campaignLabels)
        {
            if (series == null || series.Count == 0 || campaignLabels == null || campaignLabels.Count == 0)
            {
                return "[]";
            }

            string[] palette = new[] { BrandColor, "#ef6c00", "#2e7d32", "#6a1b9a", "#00838f", "#002B51", "#fbc02d", "#616161" };
            List<object> datasets = new List<object>();
            for (int i = 0; i < series.Count; i++)
            {
                DonationReportSeriesRow row = series[i];
                datasets.Add(new
                {
                    label = row.Label,
                    data = row.Values,
                    borderColor = palette[i % palette.Length],
                    backgroundColor = palette[i % palette.Length],
                    tension = 0.2,
                    fill = false,
                });
            }

            return JsonSerializer.Serialize(datasets, JsonOptions);
        }

        private static string BuildFoodBanksPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            var top = snapshot.FoodBanks.Take(15).ToList();
            string labels = JsonSerializer.Serialize(top.Select(f => f.FoodBankName), JsonOptions);
            IList<DonationReportFoodBankRow> officialBanks = snapshot.Filters?.AllPeriodoOficial?.FoodBanks
                ?? new List<DonationReportFoodBankRow>();
            IList<DonationReportFoodBankRow> foraBanks = snapshot.Filters?.AllForaPeriodoOficial?.FoodBanks
                ?? new List<DonationReportFoodBankRow>();
            Dictionary<string, double> officialLookup = officialBanks.ToDictionary(b => b.FoodBankName, b => b.PaidAmount);
            Dictionary<string, double> foraLookup = foraBanks.ToDictionary(b => b.FoodBankName, b => b.PaidAmount);
            string periodoOficialAmounts = JsonSerializer.Serialize(
                top.Select(f => Math.Round(officialLookup.GetValueOrDefault(f.FoodBankName, 0d), 2)),
                JsonOptions);
            string foraPeriodoAmounts = JsonSerializer.Serialize(
                top.Select(f => Math.Round(foraLookup.GetValueOrDefault(f.FoodBankName, 0d), 2)),
                JsonOptions);
            string shares = JsonSerializer.Serialize(top.Select(f => Math.Round(f.SharePercent, 1)), JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Por banco alimentar</h1><p id=\"foodBankIntro\">Distribuição geográfica das doações confirmadas.</p></section>");
            body.AppendLine("<section class=\"chart-row\"><div class=\"card chart-card\"><h2>Volume doado (€)</h2><canvas id=\"fbAmountChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Quota (%)</h2><canvas id=\"fbShareChart\"></canvas></div></section>");
            body.AppendLine("<section class=\"card\"><table><thead><tr><th>Banco alimentar</th><th>Doado (€)</th><th>Doações</th><th>Unidades</th><th>Quota</th></tr></thead><tbody id=\"foodBankTableBody\">");
            foreach (DonationReportFoodBankRow row in snapshot.FoodBanks)
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.FoodBankName)}</td><td>{FormatCurrency(row.PaidAmount)}</td><td>{row.PaidCount}</td><td>{row.ProductUnits:N0}</td><td>{FormatPercent(row.SharePercent)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('fbAmountChart'), {{
  type: 'bar',
  data: {{
    labels: {labels},
    datasets: [
      {{ label: 'Período oficial', data: {periodoOficialAmounts}, backgroundColor: '{BrandColor}' }},
      {{ label: 'Fora do período oficial', data: {foraPeriodoAmounts}, backgroundColor: '#002B51' }}
    ]
  }},
  options: {{
    indexAxis: 'y',
    responsive: true,
    interaction: {{ mode: 'index', intersect: false }},
    scales: {{
      x: {{ stacked: true }},
      y: {{ stacked: true }}
    }}
  }}
}});
new Chart(document.getElementById('fbShareChart'), {{ type: 'pie', data: {{ labels: {labels}, datasets: [{{ data: {shares} }}] }}, options: {{ responsive: true }} }});
</script>";

            return WrapPage(siteTitle, "food-banks.html", "Bancos alimentares", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildDonorsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            (string labelsJson, string datasetsJson) = BuildDonorsCrossTabChartData(snapshot.Donors);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Doadores</h1><p id=\"donorsIntro\">Tabela cruzada de doadores distintos com doações confirmadas (bancos alimentares × campanhas).</p></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Doadores por banco alimentar e campanha</h2><canvas id=\"donorsChart\"></canvas></section>");
            body.AppendLine("<section class=\"card table-scroll\"><table class=\"donors-cross-tab\"><thead id=\"donorsTableHead\">");
            body.AppendLine(BuildDonorsCrossTabHead(snapshot.Donors));
            body.AppendLine("</thead><tbody id=\"donorsTableBody\">");
            body.AppendLine(BuildDonorsCrossTabBody(snapshot.Donors));
            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('donorsChart'), {{
  type: 'line',
  data: {{
    labels: {labelsJson},
    datasets: {datasetsJson}
  }},
  options: {{
    responsive: true,
    interaction: {{ mode: 'index', intersect: false }}
  }}
}});
</script>";

            return WrapPage(siteTitle, "donors.html", "Doadores", body.ToString(), script, snapshot.GeneratedAtUtc, showFoodBankFilter: true);
        }

        private static (string LabelsJson, string DatasetsJson) BuildDonorsCrossTabChartData(
            IList<DonationReportDonorCampaignFoodBankRow> rows)
        {
            List<(string Key, string Name)> campaigns = GetDonorsCrossTabCampaigns(rows);
            List<(int Id, string Name)> foodBanks = GetDonorsCrossTabFoodBanks(rows);
            Dictionary<(string CampaignKey, int FoodBankId), int> lookup = rows.ToDictionary(
                row => (row.CampaignKey, row.FoodBankId),
                row => row.DistinctDonorCount);

            string[] palette = new[] { BrandColor, "#ef6c00", "#2e7d32", "#6a1b9a", "#00838f", "#002B51", "#fbc02d", "#616161" };
            List<string> labels = campaigns.Select(campaign => campaign.Name).ToList();
            List<object> datasets = new List<object>();

            for (int foodBankIndex = 0; foodBankIndex < foodBanks.Count; foodBankIndex++)
            {
                (int foodBankId, string foodBankName) = foodBanks[foodBankIndex];
                List<int> data = campaigns
                    .Select(campaign =>
                    {
                        lookup.TryGetValue((campaign.Key, foodBankId), out int cellValue);
                        return cellValue;
                    })
                    .ToList();

                string color = palette[foodBankIndex % palette.Length];
                datasets.Add(new
                {
                    label = foodBankName,
                    data,
                    borderColor = color,
                    backgroundColor = color,
                    tension = 0.2,
                    fill = false,
                });
            }

            return (
                JsonSerializer.Serialize(labels, JsonOptions),
                JsonSerializer.Serialize(datasets, JsonOptions));
        }

        private static string BuildDonorsCrossTabHead(IList<DonationReportDonorCampaignFoodBankRow> rows)
        {
            List<string> campaignNames = GetDonorsCrossTabCampaigns(rows)
                .Select(campaign => campaign.Name)
                .ToList();

            StringBuilder head = new StringBuilder();
            head.Append("<tr><th scope=\"col\">Banco alimentar</th>");
            foreach (string campaignName in campaignNames)
            {
                head.Append("<th scope=\"col\">").Append(WebUtility.HtmlEncode(campaignName)).Append("</th>");
            }

            head.Append("<th scope=\"col\">Total</th></tr>");
            return head.ToString();
        }

        private static string BuildDonorsCrossTabBody(IList<DonationReportDonorCampaignFoodBankRow> rows)
        {
            List<(string Key, string Name)> campaigns = GetDonorsCrossTabCampaigns(rows);
            List<(int Id, string Name)> foodBanks = GetDonorsCrossTabFoodBanks(rows);
            Dictionary<(string CampaignKey, int FoodBankId), int> lookup = rows.ToDictionary(
                row => (row.CampaignKey, row.FoodBankId),
                row => row.DistinctDonorCount);

            if (campaigns.Count == 0 || foodBanks.Count == 0)
            {
                return string.Empty;
            }

            int[] columnTotals = new int[campaigns.Count];
            StringBuilder body = new StringBuilder();

            foreach ((int foodBankId, string foodBankName) in foodBanks)
            {
                body.Append("<tr><th scope=\"row\">").Append(WebUtility.HtmlEncode(foodBankName)).Append("</th>");
                int rowTotal = 0;
                for (int columnIndex = 0; columnIndex < campaigns.Count; columnIndex++)
                {
                    lookup.TryGetValue((campaigns[columnIndex].Key, foodBankId), out int cellValue);
                    rowTotal += cellValue;
                    columnTotals[columnIndex] += cellValue;
                    body.Append("<td>").Append(cellValue.ToString("N0", PtCulture)).Append("</td>");
                }

                body.Append("<td><strong>").Append(rowTotal.ToString("N0", PtCulture)).Append("</strong></td></tr>");
            }

            int grandTotal = 0;
            body.Append("<tr><th scope=\"row\">Total</th>");
            foreach (int columnTotal in columnTotals)
            {
                grandTotal += columnTotal;
                body.Append("<td><strong>").Append(columnTotal.ToString("N0", PtCulture)).Append("</strong></td>");
            }

            body.Append("<td><strong>").Append(grandTotal.ToString("N0", PtCulture)).Append("</strong></td></tr>");
            return body.ToString();
        }

        private static List<(string Key, string Name)> GetDonorsCrossTabCampaigns(
            IList<DonationReportDonorCampaignFoodBankRow> rows)
        {
            return rows
                .GroupBy(row => row.CampaignKey)
                .Select(group => (Key: group.Key, Name: group.First().CampaignName))
                .OrderBy(campaign => campaign.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static List<(int Id, string Name)> GetDonorsCrossTabFoodBanks(
            IList<DonationReportDonorCampaignFoodBankRow> rows)
        {
            return rows
                .GroupBy(row => row.FoodBankId)
                .Select(group => (
                    Id: group.Key,
                    Name: group.First().FoodBankName,
                    Total: group.Sum(row => row.DistinctDonorCount)))
                .OrderByDescending(foodBank => foodBank.Total)
                .ThenBy(foodBank => foodBank.Name, StringComparer.OrdinalIgnoreCase)
                .Select(foodBank => (foodBank.Id, foodBank.Name))
                .ToList();
        }

        private static string BuildProductsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            var top = snapshot.Products.Take(20).ToList();
            string labels = JsonSerializer.Serialize(top.Select(p => p.ProductName), JsonOptions);
            string quantities = JsonSerializer.Serialize(top.Select(p => p.Quantity), JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine(
                "<section class=\"card\"><h1>Por produto doado</h1>"
                + "<p id=\"productIntro\">Produtos doados (doações confirmadas).</p>"
                + "<p id=\"productFilterSummary\">Campanha: Todas as campanhas · "
                + "Banco alimentar: Todos os bancos alimentares · Período: Todas as doações</p></section>");
            body.AppendLine("<section class=\"card chart-card\"><canvas id=\"productChart\"></canvas></section>");
            body.AppendLine("<section class=\"card\"><table><thead><tr><th>Produto</th><th>Unidade</th><th>Quantidade</th><th>Valor (€)</th><th>Quota</th></tr></thead><tbody id=\"productTableBody\">");
            foreach (DonationReportProductRow row in snapshot.Products)
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.ProductName)}</td><td>{WebUtility.HtmlEncode(row.UnitOfMeasure)}</td><td>{row.Quantity:N0}</td><td>{FormatCurrency(row.Value)}</td><td>{FormatPercent(row.SharePercent)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('productChart'), {{
  type: 'bar',
  data: {{ labels: {labels}, datasets: [{{ label: 'Unidades', data: {quantities}, backgroundColor: '#ef6c00' }}] }},
  options: {{ indexAxis: 'y', plugins: {{ legend: {{ display: false }} }} }}
}});
</script>";

            return WrapPage(
                siteTitle,
                "products.html",
                "Produtos",
                body.ToString(),
                script,
                snapshot.GeneratedAtUtc,
                showFoodBankFilter: true,
                foodBankFilterOptions: snapshot.Filters?.All?.FoodBanks ?? snapshot.FoodBanks);
        }

        private static string BuildPaymentsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportSummary summary = snapshot.Summary;
            DonationReportCampaignComparison comparison = snapshot.Filters?.Comparison ?? new DonationReportCampaignComparison();
            string labels = JsonSerializer.Serialize(snapshot.Payments.Select(p => p.PaymentTypeLabel), JsonOptions);
            string amounts = JsonSerializer.Serialize(snapshot.Payments.Select(p => Math.Round(p.PaidAmount, 2)), JsonOptions);
            string avgTickets = JsonSerializer.Serialize(snapshot.Payments.Select(p => Math.Round(p.AveragePaidAmount, 2)), JsonOptions);
            string maxTickets = JsonSerializer.Serialize(snapshot.Payments.Select(p => Math.Round(p.MaxPaidAmount, 2)), JsonOptions);
            string campaignLabels = JsonSerializer.Serialize(comparison.CampaignLabels, JsonOptions);
            string campaignAverages = JsonSerializer.Serialize(comparison.CampaignAverageDonations.Select(v => Math.Round(v, 2)), JsonOptions);
            string campaignMaximums = JsonSerializer.Serialize(comparison.CampaignMaxDonations.Select(v => Math.Round(v, 2)), JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Por método de pagamento</h1><p>Mix de receita, doação média e maior doação por método e campanha.</p></section>");
            body.AppendLine("<section class=\"kpi-grid\" id=\"paymentKpiGrid\">");
            body.Append(KpiCard("Maior doação (global)", FormatCurrency(summary.MaxSingleDonation), "Valor máximo entre doações concretizadas"));
            body.AppendLine("</section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Receita por método</h2><canvas id=\"payAmountChart\"></canvas></section>");
            body.AppendLine("<section class=\"chart-row\"><div class=\"card chart-card\"><h2>Doação média</h2><canvas id=\"payAvgChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Máximo por método</h2><canvas id=\"payMaxChart\"></canvas></div></section>");
            body.AppendLine("<section class=\"chart-row\"><div class=\"card chart-card\"><h2>Média por campanha</h2><p>Média entre doações concretizadas.</p><canvas id=\"payCampaignAvgChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Máximo por campanha</h2><p>Maior doação paga.</p><canvas id=\"payCampaignMaxChart\"></canvas></div></section>");
            body.AppendLine("<section class=\"card\"><table><thead><tr><th>Método</th><th>Doado (€)</th><th>Doações</th><th>Doação média</th><th>Máximo (€)</th><th>Quota</th></tr></thead><tbody id=\"paymentTableBody\">");
            foreach (DonationReportPaymentRow row in snapshot.Payments)
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.PaymentTypeLabel)}</td><td>{FormatCurrency(row.PaidAmount)}</td><td>{row.PaidCount}</td><td>{FormatCurrency(row.AveragePaidAmount)}</td><td>{FormatCurrency(row.MaxPaidAmount)}</td><td>{FormatPercent(row.SharePercent)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('payAmountChart'), {{ type: 'doughnut', data: {{ labels: {labels}, datasets: [{{ data: {amounts} }}] }}, options: {{ responsive: true }} }});
new Chart(document.getElementById('payAvgChart'), {{ type: 'bar', data: {{ labels: {labels}, datasets: [{{ label: 'Doação média (€)', data: {avgTickets}, backgroundColor: '{BrandColor}' }}] }}, options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }} }});
new Chart(document.getElementById('payMaxChart'), {{ type: 'bar', data: {{ labels: {labels}, datasets: [{{ label: 'Máximo (€)', data: {maxTickets}, backgroundColor: '#002B51' }}] }}, options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }} }});
new Chart(document.getElementById('payCampaignAvgChart'), {{ type: 'bar', data: {{ labels: {campaignLabels}, datasets: [{{ label: 'Média (€)', data: {campaignAverages}, backgroundColor: '{BrandColor}' }}] }}, options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }} }});
new Chart(document.getElementById('payCampaignMaxChart'), {{ type: 'bar', data: {{ labels: {campaignLabels}, datasets: [{{ label: 'Máximo (€)', data: {campaignMaximums}, backgroundColor: '#002B51' }}] }}, options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }} }});
</script>";

            return WrapPage(siteTitle, "payments.html", "Doações", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildTimingPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportTemporalAnalysis temporal = snapshot.TemporalAnalysis ?? new DonationReportTemporalAnalysis();
            string hourLabels = JsonSerializer.Serialize(temporal.HourlyDistribution.Select(h => h.HourLabel), JsonOptions);
            string hourCounts = JsonSerializer.Serialize(temporal.HourlyDistribution.Select(h => h.PaidCount), JsonOptions);
            string hourAmounts = JsonSerializer.Serialize(temporal.HourlyDistribution.Select(h => Math.Round(h.PaidAmount, 2)), JsonOptions);
            string weekdayLabels = JsonSerializer.Serialize(temporal.WeekdayDistribution.Select(d => d.DayLabel), JsonOptions);
            string weekdayCounts = JsonSerializer.Serialize(temporal.WeekdayDistribution.Select(d => d.PaidCount), JsonOptions);
            string weekdayAmounts = JsonSerializer.Serialize(temporal.WeekdayDistribution.Select(d => Math.Round(d.PaidAmount, 2)), JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Análise temporal</h1>");
            body.AppendLine("<p>Distribuição das doações concretizadas por hora do dia e por dia da semana (hora local de registo).</p></section>");

            body.AppendLine("<section class=\"kpi-grid\" id=\"timingKpiGrid\">");
            body.Append(KpiCard("Hora com mais doações", temporal.PeakHourLabel, $"{temporal.PeakHourCount:N0} doações concretizadas"));
            body.Append(KpiCard("Dia com mais doações", temporal.PeakDayLabel, $"{temporal.PeakDayCount:N0} doações concretizadas"));
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"chart-row\">");
            body.AppendLine("<div class=\"card chart-card\"><h2>Doações por hora do dia</h2><canvas id=\"hourCountChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Volume doado por hora (€)</h2><canvas id=\"hourAmountChart\"></canvas></div>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"chart-row\">");
            body.AppendLine("<div class=\"card chart-card\"><h2>Doações por dia da semana</h2><canvas id=\"weekdayCountChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Volume doado por dia da semana (€)</h2><canvas id=\"weekdayAmountChart\"></canvas></div>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"card\"><h2>Resumo</h2><ul class=\"insights\">");
            body.AppendLine($"<li><strong>Pico horário:</strong> {WebUtility.HtmlEncode(temporal.PeakHourLabel)} concentra {temporal.PeakHourCount:N0} doações concretizadas.</li>");
            body.AppendLine($"<li><strong>Pico semanal:</strong> {WebUtility.HtmlEncode(temporal.PeakDayLabel)} é o dia com mais doações ({temporal.PeakDayCount:N0}).</li>");
            body.AppendLine("</ul></section>");

            body.AppendLine("<section class=\"card\"><h2>Detalhe por hora</h2><table><thead><tr><th>Hora</th><th>Doações</th><th>Volume (€)</th></tr></thead><tbody>");
            foreach (DonationReportHourlyPoint row in temporal.HourlyDistribution.Where(h => h.PaidCount > 0).OrderByDescending(h => h.PaidCount))
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.HourLabel)}</td><td>{row.PaidCount:N0}</td><td>{FormatCurrency(row.PaidAmount)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            body.AppendLine("<section class=\"card\"><h2>Detalhe por dia da semana</h2><table><thead><tr><th>Dia</th><th>Doações</th><th>Volume (€)</th></tr></thead><tbody>");
            foreach (DonationReportWeekdayPoint row in temporal.WeekdayDistribution)
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.DayLabel)}</td><td>{row.PaidCount:N0}</td><td>{FormatCurrency(row.PaidAmount)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('hourCountChart'), {{
  type: 'bar',
  data: {{ labels: {hourLabels}, datasets: [{{ label: 'Doações', data: {hourCounts}, backgroundColor: '{BrandColor}' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('hourAmountChart'), {{
  type: 'line',
  data: {{ labels: {hourLabels}, datasets: [{{ label: '€ doados', data: {hourAmounts}, borderColor: '{BrandColor}', backgroundColor: 'rgba(0,104,195,0.12)', fill: true, tension: 0.25 }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('weekdayCountChart'), {{
  type: 'bar',
  data: {{ labels: {weekdayLabels}, datasets: [{{ label: 'Doações', data: {weekdayCounts}, backgroundColor: '{BrandColor}' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('weekdayAmountChart'), {{
  type: 'bar',
  data: {{ labels: {weekdayLabels}, datasets: [{{ label: '€ doados', data: {weekdayAmounts}, backgroundColor: '#002B51' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
</script>";

            return WrapPage(siteTitle, "timing.html", "Horários", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildCrossAnalysisPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            var topCross = snapshot.FoodBankByProduct.Take(15).ToList();
            string crossLabels = JsonSerializer.Serialize(topCross.Select(c => $"{c.DimensionA} · {c.DimensionB}"), JsonOptions);
            string crossCounts = JsonSerializer.Serialize(topCross.Select(c => c.Count), JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Análise cruzada</h1><p>Combinações entre dimensões para identificar padrões operacionais.</p></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Top combinações banco × produto (unidades)</h2><canvas id=\"crossProductChart\"></canvas></section>");

            body.AppendLine("<section class=\"card\"><h2>Campanha × método de pagamento</h2><table><thead><tr><th>Campanha</th><th>Pagamento</th><th>Valor (€)</th><th>Doações</th></tr></thead><tbody>");
            foreach (DonationReportCrossRow row in snapshot.CampaignByPayment.Take(30))
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.DimensionA)}</td><td>{WebUtility.HtmlEncode(row.DimensionB)}</td><td>{FormatCurrency(row.Amount)}</td><td>{row.Count}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            body.AppendLine("<section class=\"card\"><h2>Banco alimentar × método de pagamento</h2><table><thead><tr><th>Banco alimentar</th><th>Pagamento</th><th>Valor (€)</th><th>Doações</th></tr></thead><tbody>");
            foreach (DonationReportCrossRow row in snapshot.FoodBankByPayment.Take(30))
            {
                body.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.DimensionA)}</td><td>{WebUtility.HtmlEncode(row.DimensionB)}</td><td>{FormatCurrency(row.Amount)}</td><td>{row.Count}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('crossProductChart'), {{
  type: 'bar',
  data: {{ labels: {crossLabels}, datasets: [{{ label: 'Unidades', data: {crossCounts}, backgroundColor: '#00838f' }}] }},
  options: {{ indexAxis: 'y', plugins: {{ legend: {{ display: false }} }} }}
}});
</script>";

            return WrapPage(siteTitle, "cross-analysis.html", "Análise cruzada", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildSubscriptionsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportSubscriptionSection subscriptions = snapshot.Subscriptions ?? new DonationReportSubscriptionSection();
            DonationReportCampaignComparison comparison = snapshot.Filters?.Comparison ?? new DonationReportCampaignComparison();
            string campaignLabels = JsonSerializer.Serialize(comparison.CampaignLabels, JsonOptions);
            string campaignSubscriptionCounts = JsonSerializer.Serialize(comparison.CampaignSubscriptionCounts, JsonOptions);
            string subscriptionCountByStatusDatasets = BuildSubscriptionCountByStatusDatasetsJson(comparison.SubscriptionCountByStatusSeries);
            string campaignDonationCounts = JsonSerializer.Serialize(comparison.CampaignDonationCounts, JsonOptions);
            string donationCountByStatusDatasets = BuildDonationCountByStatusDatasetsJson(comparison.DonationCountByStatusSeries);
            string statusLabels = JsonSerializer.Serialize(
                subscriptions.StatusBreakdown.Select(row => row.StatusLabel),
                JsonOptions);
            string statusCounts = JsonSerializer.Serialize(
                subscriptions.StatusBreakdown.Select(row => row.Count),
                JsonOptions);
            string frequencyLabels = JsonSerializer.Serialize(
                subscriptions.FrequencyBreakdown.Select(row => row.FrequencyLabel),
                JsonOptions);
            string frequencySubscriptionCounts = JsonSerializer.Serialize(
                subscriptions.FrequencyBreakdown.Select(row => row.SubscriptionCount),
                JsonOptions);
            string frequencyPaidAmounts = JsonSerializer.Serialize(
                subscriptions.FrequencyBreakdown.Select(row => Math.Round(row.TotalPaidAmount, 2)),
                JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Subscrições</h1><p id=\"subscriptionIntro\">Doações recorrentes e respetivo desempenho.</p></section>");

            body.AppendLine("<section class=\"kpi-grid\" id=\"subscriptionKpiGrid\">");
            body.Append(KpiCard(
                "Total via subscrições (doado)",
                FormatCurrency(subscriptions.TotalPaidAmount),
                "Apenas doações com pagamento confirmado"));
            body.Append(KpiCard(
                "Subscrições",
                subscriptions.SubscriptionCount.ToString(PtCulture),
                "Subscrições com doações associadas"));
            body.Append(KpiCard(
                "Doações concretizadas",
                subscriptions.PaidDonationCount.ToString(PtCulture),
                "Doações de subscrição confirmadas"));
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"chart-row\">");
            body.AppendLine("<div class=\"card chart-card\"><h2>Subscrições por estado</h2><canvas id=\"subscriptionStatusChart\"></canvas></div>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"card chart-card\"><h2>Número de subscrições por campanha (total e por estado)</h2><p>Subscrições atribuídas à campanha da doação inicial, com repartição por estado.</p><canvas id=\"campaignSubscriptionCountChart\"></canvas></section>");
            body.AppendLine("<section class=\"card chart-card\"><h2>Número de doações por campanha (total e por estado)</h2><p>Total de doações e repartição por estado de pagamento em cada campanha.</p><canvas id=\"campaignDonationCountChart\"></canvas></section>");

            body.AppendLine("<section class=\"card\"><h2>Subscrições por estado</h2><table><thead><tr><th>Estado</th><th>Subscrições</th><th>Partilha</th></tr></thead><tbody id=\"subscriptionStatusTableBody\">");
            foreach (DonationReportSubscriptionStatusRow row in subscriptions.StatusBreakdown)
            {
                body.AppendLine(
                    $"<tr><td>{WebUtility.HtmlEncode(row.StatusLabel)}</td><td>{row.Count}</td><td>{FormatPercent(row.SharePercent)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            body.AppendLine("<section class=\"chart-row\">");
            body.AppendLine("<div class=\"card chart-card\"><h2>Subscrições por frequência</h2><canvas id=\"subscriptionFrequencyCountChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Total doado por frequência (€)</h2><canvas id=\"subscriptionFrequencyAmountChart\"></canvas></div>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"card\"><h2>Por frequência</h2>");
            if (subscriptions.ForecastPeriodEnd.HasValue)
            {
                body.AppendLine(
                    $"<p class=\"meta\" id=\"subscriptionForecastPeriod\">Previsão para subscrições ativas até {FormatDate(subscriptions.ForecastPeriodEnd.Value)} (desde {FormatDate(subscriptions.ForecastPeriodStart ?? snapshot.GeneratedAtUtc)}).</p>");
            }
            else
            {
                body.AppendLine("<p class=\"meta\" id=\"subscriptionForecastPeriod\"></p>");
            }

            body.AppendLine("<table><thead><tr><th>Frequência</th><th>Subscrições</th><th>Partilha</th><th>Total doado (€)</th><th>Média doação (€)</th><th>Previsto período (€)</th></tr></thead><tbody id=\"subscriptionFrequencyTableBody\">");
            foreach (DonationReportSubscriptionFrequencyRow row in subscriptions.FrequencyBreakdown)
            {
                body.AppendLine(
                    $"<tr><td>{WebUtility.HtmlEncode(row.FrequencyLabel)}</td><td>{row.SubscriptionCount}</td><td>{FormatPercent(row.SubscriptionSharePercent)}</td><td>{FormatCurrency(row.TotalPaidAmount)}</td><td>{FormatCurrency(row.AverageDonationAmount)}</td><td>{FormatCurrency(row.ExpectedUpcomingAmount)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('subscriptionStatusChart'), {{
  type: 'doughnut',
  data: {{ labels: {statusLabels}, datasets: [{{ data: {statusCounts}, backgroundColor: ['#2e7d32','#00838f','{BrandColor}','#616161','#c62828'] }}] }},
  options: {{ responsive: true }}
}});
new Chart(document.getElementById('campaignSubscriptionCountChart'), {{
  type: 'bar',
  data: {{
    labels: {campaignLabels},
    datasets: {subscriptionCountByStatusDatasets}.concat([{{
      type: 'line', label: 'Total', data: {campaignSubscriptionCounts},
      borderColor: '#002B51', backgroundColor: '#002B51', tension: 0.2, order: 0
    }}])
  }},
  options: {{
    responsive: true,
    interaction: {{ mode: 'index', intersect: false }},
    scales: {{ x: {{ stacked: true }}, y: {{ stacked: true, beginAtZero: true, ticks: {{ precision: 0 }} }} }}
  }}
}});
new Chart(document.getElementById('campaignDonationCountChart'), {{
  type: 'bar',
  data: {{
    labels: {campaignLabels},
    datasets: {donationCountByStatusDatasets}.concat([{{
      type: 'line', label: 'Total', data: {campaignDonationCounts},
      borderColor: '#002B51', backgroundColor: '#002B51', tension: 0.2, order: 0
    }}])
  }},
  options: {{
    responsive: true,
    interaction: {{ mode: 'index', intersect: false }},
    scales: {{ x: {{ stacked: true }}, y: {{ stacked: true, beginAtZero: true, ticks: {{ precision: 0 }} }} }}
  }}
}});
new Chart(document.getElementById('subscriptionFrequencyCountChart'), {{
  type: 'bar',
  data: {{ labels: {frequencyLabels}, datasets: [{{ label: 'Subscrições', data: {frequencySubscriptionCounts}, backgroundColor: '{BrandColor}' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('subscriptionFrequencyAmountChart'), {{
  type: 'bar',
  data: {{ labels: {frequencyLabels}, datasets: [{{ label: '€ doados', data: {frequencyPaidAmounts}, backgroundColor: '#002B51' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
</script>";

            return WrapPage(siteTitle, "subscriptions.html", "Subscrições", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildReferralsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportReferralSection referrals = snapshot.Referrals ?? new DonationReportReferralSection();
            string openLabels = JsonSerializer.Serialize(
                referrals.OpenEvolution.Select(point => point.Date.ToString("dd/MM/yyyy", PtCulture)),
                JsonOptions);
            int cumulativeOpens = 0;
            string cumulativeOpenCounts = JsonSerializer.Serialize(
                referrals.OpenEvolution.Select(point => cumulativeOpens += point.Count),
                JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Referências</h1><p>Desempenho das campanhas de referência e respetivos links de doação.</p></section>");
            body.AppendLine("<section class=\"kpi-grid\" id=\"referralKpiGrid\">");
            body.Append(KpiCard("Referências", referrals.ReferralCount.ToString(PtCulture), "Total de links de referência criados"));
            body.Append(KpiCard("Ativas", referrals.ActiveReferralCount.ToString(PtCulture), "Links de referência ativos"));
            body.Append(KpiCard("Inativas", referrals.InactiveReferralCount.ToString(PtCulture), "Links de referência inativos"));
            body.Append(KpiCard("Receita de referências", FormatCurrency(referrals.TotalPaidAmount), "Doações com pagamento confirmado"));
            body.Append(KpiCard("Doações atribuídas", referrals.DonationCount.ToString(PtCulture), $"{referrals.PaidDonationCount.ToString(PtCulture)} pagas"));
            body.Append(KpiCard("Aberturas registadas", referrals.TotalLinkOpenCount.ToString(PtCulture), "Links e QR codes, todas as referências"));
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"card chart-card\"><h2>Evolução das aberturas do link / QR code</h2><p>Aberturas acumuladas por dia, somadas para todas as referências.</p>");
            if (referrals.OpenEvolution.Count > 0)
            {
                body.AppendLine("<canvas id=\"referralOpenEvolutionChart\"></canvas>");
            }
            else
            {
                body.AppendLine("<p class=\"meta\">Ainda não há aberturas registadas.</p>");
            }

            body.AppendLine("</section>");
            body.AppendLine("<section class=\"card\"><h2>Desempenho por referência</h2>");
            body.AppendLine("<table><thead><tr><th>ID interno</th><th>Estado</th><th>Visibilidade</th><th>Criada</th><th>Aberturas</th><th>Doações</th><th>Pagas</th><th>Receita (€)</th><th>Média paga (€)</th><th>Conversão</th></tr></thead><tbody>");
            foreach (DonationReportReferralRow referral in referrals.Referrals
                .OrderByDescending(row => row.PaidAmount)
                .ThenBy(row => row.ReferralId))
            {
                body.AppendLine(
                    $"<tr><td>{referral.ReferralId.ToString(PtCulture)}</td><td>{(referral.Active ? "Ativa" : "Inativa")}</td><td>{(referral.IsPublic ? "Pública" : "Privada")}</td><td>{FormatDate(referral.CreateDate)}</td><td>{referral.LinkOpenCount.ToString("N0", PtCulture)}</td><td>{referral.DonationCount.ToString("N0", PtCulture)}</td><td>{referral.PaidDonationCount.ToString("N0", PtCulture)}</td><td>{FormatCurrency(referral.PaidAmount)}</td><td>{FormatCurrency(referral.AveragePaidAmount)}</td><td>{FormatPercent(referral.ConversionPercent)}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = referrals.OpenEvolution.Count == 0
                ? string.Empty
                : $@"
<script>
new Chart(document.getElementById('referralOpenEvolutionChart'), {{
  type: 'line',
  data: {{
    labels: {openLabels},
    datasets: [{{
      label: 'Aberturas acumuladas',
      data: {cumulativeOpenCounts},
      borderColor: '{BrandColor}',
      backgroundColor: 'rgba(0, 104, 195, 0.15)',
      fill: true,
      tension: 0.2,
      pointRadius: 3
    }}]
  }},
  options: {{ responsive: true, scales: {{ y: {{ beginAtZero: true, ticks: {{ precision: 0 }} }} }} }}
}});
</script>";

            return WrapPage(
                siteTitle,
                "referrals.html",
                "Referências",
                body.ToString(),
                script,
                snapshot.GeneratedAtUtc,
                showCampaignFilter: false,
                showPeriodoOficialFilter: false);
        }

        private static string BuildSubscriptionListPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\">");
            body.AppendLine("<h1>Lista de subscrições</h1>");
            body.AppendLine("<p id=\"subscriptionListIntro\">Todas as subscrições no âmbito do filtro selecionado.</p>");
            body.AppendLine("<p class=\"meta\" id=\"subscriptionListFilterSummary\"></p>");
            body.AppendLine("<p><a href=\"subscriptions.html\" id=\"subscriptionListBackLink\">← Voltar ao resumo de subscrições</a> · <a href=\"subscription-list.html\" id=\"subscriptionListClearFilters\">Limpar filtros de estado e frequência</a></p>");
            body.AppendLine("</section>");
            body.AppendLine("<section class=\"card\">");
            body.AppendLine("<table><thead><tr><th>Estado</th><th>Frequência</th><th>Criada</th><th>Doações concretizadas</th><th>Total doado (€)</th></tr></thead><tbody id=\"subscriptionListTableBody\"></tbody></table>");
            body.AppendLine("<nav id=\"subscriptionListPagination\" class=\"pagination\" aria-label=\"Paginação de subscrições\"></nav>");
            body.AppendLine("</section>");

            return WrapPage(siteTitle, "subscription-list.html", "Lista de subscrições", body.ToString(), string.Empty, snapshot.GeneratedAtUtc);
        }

        private static string BuildUserLoginsPage(DonationReportSnapshot snapshot, string siteTitle)
        {
            DonationReportUserLoginSection userLogins = snapshot.Filters?.All?.UserLogins
                ?? new DonationReportUserLoginSection();
            string providerLabels = JsonSerializer.Serialize(
                userLogins.Providers.Select(row => row.ProviderDisplayName),
                JsonOptions);
            string loginCounts = JsonSerializer.Serialize(
                userLogins.Providers.Select(row => row.LoginCount),
                JsonOptions);
            string registrationCounts = JsonSerializer.Serialize(
                userLogins.Providers.Select(row => row.RegisteredUserCount),
                JsonOptions);

            StringBuilder body = new StringBuilder();
            body.AppendLine("<section class=\"card\"><h1>Autenticação de utilizadores</h1><p id=\"userLoginIntro\">Inícios de sessão e registos por fornecedor de autenticação.</p></section>");

            body.AppendLine("<section class=\"kpi-grid\" id=\"userLoginKpiGrid\">");
            body.Append(KpiCard(
                "Inícios de sessão",
                userLogins.TotalLogins.ToString(PtCulture),
                "Total de autenticações registadas"));
            body.Append(KpiCard(
                "Utilizadores registados",
                userLogins.TotalRegisteredUsers.ToString(PtCulture),
                "Contas não anónimas"));
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"chart-row\">");
            body.AppendLine("<div class=\"card chart-card\"><h2>Inícios de sessão por fornecedor</h2><canvas id=\"userLoginCountChart\"></canvas></div>");
            body.AppendLine("<div class=\"card chart-card\"><h2>Registos por fornecedor</h2><canvas id=\"userRegistrationCountChart\"></canvas></div>");
            body.AppendLine("</section>");

            body.AppendLine("<section class=\"card\"><h2>Por fornecedor de autenticação</h2><table><thead><tr><th>Fornecedor</th><th>Inícios de sessão</th><th>Utilizadores registados</th></tr></thead><tbody id=\"userLoginTableBody\">");
            foreach (DonationReportUserLoginProviderRow row in userLogins.Providers)
            {
                body.AppendLine(
                    $"<tr><td>{WebUtility.HtmlEncode(row.ProviderDisplayName)}</td><td>{row.LoginCount}</td><td>{row.RegisteredUserCount}</td></tr>");
            }

            body.AppendLine("</tbody></table></section>");

            string script = $@"
<script>
new Chart(document.getElementById('userLoginCountChart'), {{
  type: 'bar',
  data: {{ labels: {providerLabels}, datasets: [{{ label: 'Inícios de sessão', data: {loginCounts}, backgroundColor: '{BrandColor}' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
new Chart(document.getElementById('userRegistrationCountChart'), {{
  type: 'bar',
  data: {{ labels: {providerLabels}, datasets: [{{ label: 'Registos', data: {registrationCounts}, backgroundColor: '#002B51' }}] }},
  options: {{ responsive: true, plugins: {{ legend: {{ display: false }} }} }}
}});
</script>";

            return WrapPage(siteTitle, "user-logins.html", "Autenticação", body.ToString(), script, snapshot.GeneratedAtUtc);
        }

        private static string BuildInsightItems(DonationReportSnapshot snapshot)
        {
            StringBuilder insights = new StringBuilder();
            DonationReportSummary s = snapshot.Summary;

            if (snapshot.Payments.Count > 0)
            {
                DonationReportPaymentRow topPayment = snapshot.Payments[0];
                insights.AppendLine($"<li><strong>Método dominante:</strong> {WebUtility.HtmlEncode(topPayment.PaymentTypeLabel)} representa {FormatPercent(topPayment.SharePercent)} da receita ({FormatCurrency(topPayment.PaidAmount)}).</li>");
            }

            if (snapshot.FoodBanks.Count > 0)
            {
                DonationReportFoodBankRow topBank = snapshot.FoodBanks[0];
                insights.AppendLine($"<li><strong>Maior banco alimentar:</strong> {WebUtility.HtmlEncode(topBank.FoodBankName)} concentra {FormatPercent(topBank.SharePercent)} das doações concretizadas.</li>");
            }

            if (snapshot.Products.Count > 0)
            {
                DonationReportProductRow topProduct = snapshot.Products[0];
                insights.AppendLine($"<li><strong>Produto mais doado:</strong> {WebUtility.HtmlEncode(topProduct.ProductName)} — {topProduct.Quantity:N0} unidades ({FormatPercent(topProduct.SharePercent)}).</li>");
            }

            insights.AppendLine($"<li><strong>Eficiência de conversão:</strong> {FormatPercent(s.PaymentConversionPercent)} das intenções de doação no período resultaram em pagamento confirmado.</li>");

            return insights.ToString();
        }

        private static string WrapPage(string siteTitle, string activePage, string pageTitle, string bodyHtml, string pageScript, DateTime generatedAtUtc, bool showCampaignFilter = true, bool showPeriodoOficialFilter = true, bool showFoodBankFilter = false, string filterJson = null, IList<DonationReportFoodBankRow> foodBankFilterOptions = null)
        {
            StringBuilder html = new StringBuilder();
            html.AppendLine("<!DOCTYPE html>");
            html.AppendLine("<html lang=\"pt\">");
            html.AppendLine("<head>");
            html.AppendLine("<meta charset=\"utf-8\" />");
            html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
            html.AppendLine($"<title>{WebUtility.HtmlEncode(pageTitle)} — {WebUtility.HtmlEncode(siteTitle)}</title>");
            html.AppendLine("<link href=\"https://fonts.googleapis.com/css?family=Open+Sans:400,600,700,800\" rel=\"stylesheet\" />");
            html.AppendLine("<link rel=\"stylesheet\" href=\"styles.css\" />");
            html.AppendLine("<script src=\"https://cdn.jsdelivr.net/npm/chart.js@4.4.1/dist/chart.umd.min.js\" crossorigin=\"anonymous\"></script>");
            html.AppendLine("</head>");
            html.AppendLine($"<body data-page=\"{WebUtility.HtmlEncode(activePage)}\">");
            html.AppendLine("<header class=\"site-header\">");
            html.AppendLine($"<div class=\"brand\">{FormatBrandTitleHtml(siteTitle)}");
            html.AppendLine($"<span class=\"generated-at\">Relatório gerado em {FormatDateTime(generatedAtUtc)} UTC</span></div>");
            html.AppendLine("<nav class=\"nav\">");
            html.Append(NavLink("index.html", "Painel", activePage));
            html.Append(NavLink("campaigns.html", "Campanhas", activePage));
            html.Append(NavLink("campaign-evolution.html", "Evolução", activePage));
            html.Append(NavLink("official-period-evolution.html", "Período oficial", activePage));
            html.Append(NavLink("food-banks.html", "Bancos alimentares", activePage));
            html.Append(NavLink("donors.html", "Doadores", activePage));
            html.Append(NavLink("products.html", "Produtos", activePage));
            html.Append(NavLink("payments.html", "Doações", activePage));
            html.Append(NavLink("subscriptions.html", "Subscrições", activePage));
            html.Append(NavLink("referrals.html", "Referências", activePage));
            html.Append(NavLink("user-logins.html", "Autenticação", activePage));
            html.Append(NavLink("timing.html", "Horários", activePage));
            html.Append(NavLink("cross-analysis.html", "Análise cruzada", activePage));
            html.AppendLine("</nav>");
            if (showCampaignFilter || showPeriodoOficialFilter || showFoodBankFilter)
            {
                html.AppendLine("<div class=\"filter-bar\">");
                if (showCampaignFilter)
                {
                    html.AppendLine("<label for=\"campaignFilter\">Filtrar campanha</label>");
                    html.AppendLine("<select id=\"campaignFilter\" aria-label=\"Filtrar por campanha\"></select>");
                }

                if (showPeriodoOficialFilter)
                {
                    html.AppendLine("<label for=\"periodoOficialFilter\">Período oficial</label>");
                    html.AppendLine("<select id=\"periodoOficialFilter\" aria-label=\"Filtrar por período oficial\"></select>");
                }

                if (showFoodBankFilter)
                {
                    html.AppendLine("<label for=\"foodBankFilter\">Banco alimentar</label>");
                    html.AppendLine("<select id=\"foodBankFilter\" aria-label=\"Filtrar por banco alimentar\">");
                    html.AppendLine("<option value=\"__all__\" selected>Todos os bancos alimentares</option>");
                    foreach (DonationReportFoodBankRow foodBank in foodBankFilterOptions ?? new List<DonationReportFoodBankRow>())
                    {
                        html.Append("<option value=\"")
                            .Append(foodBank.FoodBankId.ToString(CultureInfo.InvariantCulture))
                            .Append("\">")
                            .Append(WebUtility.HtmlEncode(foodBank.FoodBankName))
                            .AppendLine("</option>");
                    }

                    html.AppendLine("</select>");
                }

                html.AppendLine("</div>");
            }

            html.AppendLine("</header>");
            html.AppendLine("<main class=\"container\">");
            html.AppendLine(bodyHtml);
            html.AppendLine("</main>");
            html.AppendLine("<footer class=\"site-footer\">");
            html.AppendLine("<p>Federação Portuguesa dos Bancos Alimentares Contra a Fome · Relatório gerado automaticamente</p>");
            html.AppendLine("</footer>");
            html.AppendLine("<script type=\"application/json\" id=\"reportFilterData\">");
            html.AppendLine(EscapeJsonForHtmlScript(filterJson ?? embeddedFilterJson));
            html.AppendLine("</script>");
            html.AppendLine(pageScript);
            html.AppendLine(
                $"<script src=\"report-filters.js?v={generatedAtUtc.Ticks.ToString(CultureInfo.InvariantCulture)}\"></script>");
            html.AppendLine("</body></html>");
            return html.ToString();
        }

        private static string NavLink(string href, string label, string activePage)
        {
            string cssClass = href.Equals(activePage, StringComparison.OrdinalIgnoreCase) ? "active" : string.Empty;
            return $"<a href=\"{href}\" class=\"{cssClass}\">{WebUtility.HtmlEncode(label)}</a>";
        }

        private static string FormatBrandTitleHtml(string siteTitle)
        {
            const string separator = " — ";
            int separatorIndex = siteTitle.IndexOf(separator, StringComparison.Ordinal);
            string linkText = separatorIndex >= 0 ? siteTitle.Substring(0, separatorIndex) : siteTitle;
            string suffix = separatorIndex >= 0 ? siteTitle.Substring(separatorIndex) : string.Empty;

            return $"<strong><a href=\"/\" class=\"brand-link\">{WebUtility.HtmlEncode(linkText)}</a>{WebUtility.HtmlEncode(suffix)}</strong>";
        }

        private static string KpiCard(string title, string value, string hint)
        {
            return $"<article class=\"kpi\"><h3>{WebUtility.HtmlEncode(title)}</h3><p class=\"kpi-value\">{WebUtility.HtmlEncode(value)}</p><p class=\"kpi-hint\">{WebUtility.HtmlEncode(hint)}</p></article>";
        }

        private static string FormatCurrency(double value)
        {
            return value.ToString("C2", PtCulture);
        }

        private static string FormatPercent(double value)
        {
            return value.ToString("0.0", PtCulture) + " %";
        }

        private static string FormatDate(DateTime value)
        {
            return value.ToString("dd/MM/yyyy", PtCulture);
        }

        private static string FormatDateTime(DateTime value)
        {
            return value.ToString("yyyy-MM-dd HH:mm", PtCulture);
        }

        private static string EscapeJsonForHtmlScript(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return "{}";
            }

            return json.Replace("</", "<\\/", StringComparison.Ordinal);
        }

        private static string BuildStylesheet()
        {
            return @":root {
  --brand: #0068C3;
  --brand-dark: #002B51;
  --bg: #f6f7f9;
  --card: #ffffff;
  --text: #1f2933;
  --muted: #52606d;
  --border: #d9e2ec;
}
* { box-sizing: border-box; }
body { margin: 0; font-family: 'Open Sans', sans-serif; background: var(--bg); color: var(--text); }
.site-header { background: var(--brand); color: #fff; padding: 1rem 1.5rem; }
.brand { font-size: 1.1rem; margin-bottom: 0.75rem; }
.brand-link { color: inherit; text-decoration: none; }
.brand-link:hover, .brand-link:focus-visible { text-decoration: underline; }
.generated-at { display: block; font-size: 0.85rem; font-weight: 400; opacity: 0.9; margin-top: 0.25rem; }
.nav { display: flex; flex-wrap: wrap; gap: 0.5rem; }
.nav a { color: #fff; text-decoration: none; padding: 0.35rem 0.75rem; border-radius: 999px; background: rgba(255,255,255,0.12); font-size: 0.9rem; }
.nav a.active, .nav a:hover { background: #fff; color: var(--brand-dark); }
.container { max-width: 1200px; margin: 0 auto; padding: 1.5rem; }
.hero { margin-bottom: 1rem; }
.hero h1 { margin: 0 0 0.25rem; }
.subtitle, .meta { color: var(--muted); margin: 0.25rem 0; }
.kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 1rem; margin-bottom: 1.5rem; }
.kpi { background: var(--card); border: 1px solid var(--border); border-radius: 12px; padding: 1rem; }
.kpi h3 { margin: 0 0 0.5rem; font-size: 0.85rem; color: var(--muted); font-weight: 600; }
.kpi-value { margin: 0; font-size: 1.5rem; font-weight: 700; color: var(--brand-dark); }
.kpi-hint { margin: 0.35rem 0 0; font-size: 0.8rem; color: var(--muted); }
.card { background: var(--card); border: 1px solid var(--border); border-radius: 12px; padding: 1rem 1.25rem; margin-bottom: 1.25rem; }
.chart-row { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 1rem; margin-bottom: 1.25rem; }
.chart-card canvas { max-height: 320px; }
table { width: 100%; border-collapse: collapse; font-size: 0.92rem; }
.table-scroll { overflow-x: auto; }
th, td { padding: 0.55rem 0.65rem; border-bottom: 1px solid var(--border); text-align: left; }
th { background: #f0f4f8; font-weight: 600; }
.insights { margin: 0; padding-left: 1.2rem; line-height: 1.6; }
.site-footer { text-align: center; color: var(--muted); font-size: 0.85rem; padding: 2rem 1rem; }
.filter-bar { margin-top: 0.75rem; display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; }
.filter-bar label { font-size: 0.9rem; }
.filter-bar select { min-width: 220px; padding: 0.35rem 0.5rem; border-radius: 8px; border: none; }
a { color: var(--brand); }
a:hover { color: var(--brand-dark); }
.kpi-value a { color: inherit; text-decoration: none; border-bottom: 1px dotted currentColor; }
.kpi-value a:hover { color: var(--brand); }
.pagination { display: flex; flex-wrap: wrap; gap: 0.35rem; margin-top: 1rem; align-items: center; }
.pagination a, .pagination span { padding: 0.35rem 0.65rem; border: 1px solid var(--border); border-radius: 8px; text-decoration: none; font-size: 0.9rem; background: #fff; color: var(--brand-dark); }
.pagination a:hover { border-color: var(--brand); color: var(--brand); }
.pagination .active { background: var(--brand); border-color: var(--brand); color: #fff; font-weight: 600; }
.pagination .disabled { opacity: 0.45; pointer-events: none; }
.pagination .summary { border: none; background: transparent; color: var(--muted); padding-left: 0; }
@media (max-width: 640px) { .kpi-value { font-size: 1.25rem; } }";
        }

        private static string BuildReportFiltersScript()
        {
            Assembly assembly = typeof(DonationReportHtmlGenerator).Assembly;
            string resourceName = assembly
                .GetManifestResourceNames()
                .First(n => n.EndsWith("report-filters.js", StringComparison.OrdinalIgnoreCase));
            using Stream stream = assembly.GetManifestResourceStream(resourceName);
            using StreamReader reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
