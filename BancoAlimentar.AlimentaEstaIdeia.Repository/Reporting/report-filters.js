(() => {
  const ALL = '__all__';
  const FOOD_BANK_ALL = '__all__';
  const PERIODO_ALL = '__periodo_all__';
  const NO_FREQUENCY = '__none__';
  const SUBSCRIPTION_PAGE_SIZE = 25;
  const BRAND_COLOR = '#0068C3';
  const CHART_PALETTE = ['#0068C3', '#ef6c00', '#2e7d32', '#6a1b9a', '#00838f', '#002B51', '#fbc02d', '#616161'];
  const fmtCurrency = (v) => new Intl.NumberFormat('pt-PT', { style: 'currency', currency: 'EUR' }).format(v || 0);
  const fmtPercent = (v) => (v || 0).toFixed(1) + ' %';
  const fmtDate = (d) => (d ? new Date(d).toLocaleDateString('pt-PT') : '—');
  const fmtDailyLabel = (d) => {
    if (!d) {
      return '—';
    }

    const date = new Date(d);
    return date.toLocaleDateString('pt-PT', { day: '2-digit', month: '2-digit' });
  };

  let payload = null;

  function normalizeKey(key) {
    return !key || key === ALL ? ALL : key;
  }

  function getCampaignKey() {
    return normalizeKey(new URLSearchParams(window.location.search).get('campaign'));
  }

  function normalizePeriodoKey(key) {
    if (key === 'true' || key === 'false') {
      return key;
    }

    return PERIODO_ALL;
  }

  function getPeriodoOficialKey() {
    return normalizePeriodoKey(new URLSearchParams(window.location.search).get('periodoOficial'));
  }

  function getFoodBankKey() {
    const key = new URLSearchParams(window.location.search).get('foodBank');
    return key || FOOD_BANK_ALL;
  }

  function setFoodBankKey(key) {
    const effectiveKey = key || FOOD_BANK_ALL;
    const url = new URL(window.location.href);
    if (effectiveKey === FOOD_BANK_ALL) {
      url.searchParams.delete('foodBank');
    } else {
      url.searchParams.set('foodBank', effectiveKey);
    }

    window.history.replaceState({}, '', url.pathname + url.search);
    applyFilter(getCampaignKey());
  }

  function getScopeDetail(campaignKey) {
    const effectiveKey = normalizeKey(campaignKey);
    if (effectiveKey === ALL) {
      return payload?.all || null;
    }

    return (payload?.campaigns || []).find((campaign) => campaign.campaignKey === effectiveKey) || null;
  }

  function getPeriodoScopedDetail(campaignKey, periodoOficial) {
    const effectiveKey = normalizeKey(campaignKey);
    const list = periodoOficial
      ? payload?.campaignsPeriodoOficial || []
      : payload?.campaignsForaPeriodoOficial || [];
    if (effectiveKey === ALL) {
      return periodoOficial ? payload?.allPeriodoOficial || null : payload?.allForaPeriodoOficial || null;
    }

    return list.find((campaign) => campaign.campaignKey === effectiveKey) || null;
  }

  function getComparison(periodoKey) {
    const effectivePeriodoKey = normalizePeriodoKey(periodoKey ?? getPeriodoOficialKey());
    if (effectivePeriodoKey === 'true') {
      return payload?.comparisonPeriodoOficial || payload?.comparison || null;
    }

    if (effectivePeriodoKey === 'false') {
      return payload?.comparisonForaPeriodoOficial || payload?.comparison || null;
    }

    return payload?.comparison || null;
  }

  function getSubscriptionListFilters() {
    const params = new URLSearchParams(window.location.search);
    const status = params.get('status') || '';
    const frequency = params.get('frequency') || '';
    const page = Math.max(1, parseInt(params.get('page') || '1', 10) || 1);
    return { status, frequency, page };
  }

  function buildSubscriptionListUrl(campaignKey, filters) {
    const url = new URL('subscription-list.html', window.location.href);
    const effectiveKey = normalizeKey(campaignKey);
    if (effectiveKey !== ALL) {
      url.searchParams.set('campaign', effectiveKey);
    }

    const periodoKey = getPeriodoOficialKey();
    if (periodoKey !== PERIODO_ALL) {
      url.searchParams.set('periodoOficial', periodoKey);
    }

    const status = filters?.status || '';
    const frequency = filters?.frequency || '';
    const page = filters?.page || 1;
    if (status) {
      url.searchParams.set('status', status);
    }

    if (frequency) {
      url.searchParams.set('frequency', frequency);
    }

    if (page > 1) {
      url.searchParams.set('page', String(page));
    }

    return url.pathname + url.search;
  }

  function setSubscriptionListFilters(filters) {
    const url = new URL(window.location.href);
    if (filters.status) {
      url.searchParams.set('status', filters.status);
    } else {
      url.searchParams.delete('status');
    }

    if (filters.frequency) {
      url.searchParams.set('frequency', filters.frequency);
    } else {
      url.searchParams.delete('frequency');
    }

    if (filters.page > 1) {
      url.searchParams.set('page', String(filters.page));
    } else {
      url.searchParams.delete('page');
    }

    window.history.replaceState({}, '', url.pathname + url.search);
    applyFilter(getCampaignKey());
  }

  function setCampaignKey(key) {
    const effectiveKey = normalizeKey(key);
    const url = new URL(window.location.href);
    if (effectiveKey === ALL) {
      url.searchParams.delete('campaign');
    } else {
      url.searchParams.set('campaign', effectiveKey);
    }

    window.history.replaceState({}, '', url.pathname + url.search);
    applyFilter(effectiveKey);
  }

  function setPeriodoOficialKey(key) {
    const effectiveKey = normalizePeriodoKey(key);
    const url = new URL(window.location.href);
    if (effectiveKey === PERIODO_ALL) {
      url.searchParams.delete('periodoOficial');
    } else {
      url.searchParams.set('periodoOficial', effectiveKey);
    }

    window.history.replaceState({}, '', url.pathname + url.search);
    applyFilter(getCampaignKey());
  }

  function getDetail(campaignKey, periodoKey) {
    const effectiveCampaignKey = normalizeKey(campaignKey);
    const effectivePeriodoKey = normalizePeriodoKey(periodoKey ?? getPeriodoOficialKey());

    if (effectivePeriodoKey === 'true') {
      if (effectiveCampaignKey === ALL) {
        return payload?.allPeriodoOficial || null;
      }

      return (payload?.campaignsPeriodoOficial || []).find((c) => c.campaignKey === effectiveCampaignKey) || null;
    }

    if (effectivePeriodoKey === 'false') {
      if (effectiveCampaignKey === ALL) {
        return payload?.allForaPeriodoOficial || null;
      }

      return (payload?.campaignsForaPeriodoOficial || []).find((c) => c.campaignKey === effectiveCampaignKey) || null;
    }

    if (effectiveCampaignKey === ALL) {
      return payload?.all || null;
    }

    return (payload?.campaigns || []).find((c) => c.campaignKey === effectiveCampaignKey) || null;
  }

  function updateNavLinks(key) {
    const effectiveKey = normalizeKey(key);
    const periodoKey = getPeriodoOficialKey();
    const listFilters = document.body.dataset.page === 'subscription-list.html' ? getSubscriptionListFilters() : null;
    document.querySelectorAll('.nav a').forEach((a) => {
      const url = new URL(a.href, window.location.origin);
      if (effectiveKey === ALL) {
        url.searchParams.delete('campaign');
      } else {
        url.searchParams.set('campaign', effectiveKey);
      }

      if (periodoKey === PERIODO_ALL) {
        url.searchParams.delete('periodoOficial');
      } else {
        url.searchParams.set('periodoOficial', periodoKey);
      }

      url.searchParams.delete('status');
      url.searchParams.delete('frequency');
      url.searchParams.delete('page');
      url.searchParams.delete('foodBank');
      const foodBankKey = document.body.dataset.page === 'donors.html' ? getFoodBankKey() : FOOD_BANK_ALL;
      if (foodBankKey !== FOOD_BANK_ALL && url.pathname.endsWith('donors.html')) {
        url.searchParams.set('foodBank', foodBankKey);
      }

      if (listFilters && url.pathname.endsWith('subscription-list.html')) {
        if (listFilters.status) {
          url.searchParams.set('status', listFilters.status);
        }

        if (listFilters.frequency) {
          url.searchParams.set('frequency', listFilters.frequency);
        }

        if (listFilters.page > 1) {
          url.searchParams.set('page', String(listFilters.page));
        }
      }

      a.href = url.pathname + url.search;
    });
  }

  function escapeHtml(text) {
    return String(text ?? '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;');
  }

  function getReportBasePath() {
    let path = window.location.pathname;
    if (!path.endsWith('/')) {
      path = path.replace(/\/[^/]*$/, '/');
    }

    if (!path.endsWith('/')) {
      path += '/';
    }

    return path;
  }

  async function loadPayload() {
    const inline = document.getElementById('reportFilterData');
    if (inline?.textContent?.trim()) {
      try {
        return JSON.parse(inline.textContent);
      } catch {
        // Fall back to fetching report-data.json.
      }
    }

    const response = await fetch(getReportBasePath() + 'report-data.json');
    if (!response.ok) {
      throw new Error('report-data.json not found');
    }

    return response.json();
  }

  function getChart(canvasId) {
    const canvas = document.getElementById(canvasId);
    if (!canvas || typeof Chart === 'undefined') {
      return null;
    }

    return Chart.getChart(canvas);
  }

  function updateSingleDatasetChart(canvasId, labels, values) {
    const chart = getChart(canvasId);
    if (!chart) {
      return;
    }

    chart.data.labels = labels;
    chart.data.datasets[0].data = values;
    chart.update();
  }

  function updateLineChart(canvasId, labels, values, label) {
    const chart = getChart(canvasId);
    if (!chart) {
      return;
    }

    chart.data.labels = labels;
    chart.data.datasets[0].data = values;
    if (label) {
      chart.data.datasets[0].label = label;
    }

    chart.update();
  }

  function updateMultiDatasetBarChart(canvasId, labels, datasets) {
    const chart = getChart(canvasId);
    if (!chart) {
      return;
    }

    chart.data.labels = labels;
    datasets.forEach((dataset, index) => {
      if (chart.data.datasets[index]) {
        chart.data.datasets[index].data = dataset.data;
        if (dataset.label) {
          chart.data.datasets[index].label = dataset.label;
        }
      }
    });

    chart.update();
  }

  function updateStackedHorizontalBarChart(canvasId, labels, datasets) {
    updateMultiDatasetBarChart(canvasId, labels, datasets);
  }

  function buildFoodBankStackedAmounts(campaignKey, bankNames) {
    const officialRows = getPeriodoScopedDetail(campaignKey, true)?.foodBanks || [];
    const foraRows = getPeriodoScopedDetail(campaignKey, false)?.foodBanks || [];
    const officialByName = Object.fromEntries(officialRows.map((r) => [r.foodBankName, r.paidAmount || 0]));
    const foraByName = Object.fromEntries(foraRows.map((r) => [r.foodBankName, r.paidAmount || 0]));
    return {
      official: bankNames.map((name) => officialByName[name] || 0),
      fora: bankNames.map((name) => foraByName[name] || 0),
    };
  }

  function ensureFoodBankAmountChartStructure(chart, stacked) {
    if (!chart) {
      return;
    }

    if (stacked) {
      chart.data.datasets[0].label = 'Período oficial';
      chart.data.datasets[0].backgroundColor = BRAND_COLOR;
      if (chart.data.datasets.length === 1) {
        chart.data.datasets.push({
          label: 'Fora do período oficial',
          data: [],
          backgroundColor: '#002B51',
        });
      }

      chart.options.scales = chart.options.scales || {};
      chart.options.scales.x = { ...(chart.options.scales.x || {}), stacked: true };
      chart.options.scales.y = { ...(chart.options.scales.y || {}), stacked: true };
      chart.options.plugins = chart.options.plugins || {};
      chart.options.plugins.legend = { ...(chart.options.plugins.legend || {}), display: true };
      chart.options.interaction = chart.options.interaction || { mode: 'index', intersect: false };
    } else {
      while (chart.data.datasets.length > 1) {
        chart.data.datasets.pop();
      }

      if (chart.options.scales?.x) {
        chart.options.scales.x.stacked = false;
      }

      if (chart.options.scales?.y) {
        chart.options.scales.y.stacked = false;
      }

      chart.options.plugins = chart.options.plugins || {};
      chart.options.plugins.legend = { ...(chart.options.plugins.legend || {}), display: false };
    }
  }

  function updateFoodBankAmountChart(campaignKey, topRows) {
    const chart = getChart('fbAmountChart');
    if (!chart) {
      return;
    }

    const periodoKey = getPeriodoOficialKey();
    const labels = topRows.map((r) => r.foodBankName);
    chart.data.labels = labels;

    if (periodoKey === PERIODO_ALL) {
      ensureFoodBankAmountChartStructure(chart, true);
      const stacked = buildFoodBankStackedAmounts(campaignKey, labels);
      chart.data.datasets[0].data = stacked.official;
      chart.data.datasets[1].label = 'Fora do período oficial';
      chart.data.datasets[1].data = stacked.fora;
      chart.data.datasets[1].backgroundColor = '#002B51';
    } else {
      ensureFoodBankAmountChartStructure(chart, false);
      chart.data.datasets[0].label =
        periodoKey === 'true' ? 'Período oficial' : 'Fora do período oficial';
      chart.data.datasets[0].data = topRows.map((r) => r.paidAmount || 0);
      chart.data.datasets[0].backgroundColor = BRAND_COLOR;
    }

    chart.update();
  }

  function getCampaignChartPeriodoData(key) {
    const effectiveKey = normalizeKey(key);
    const comparison = payload?.comparison;
    if (effectiveKey === ALL) {
      return {
        labels: comparison?.campaignLabels || [],
        official: (comparison?.campaignTotalsPeriodoOficial || []).map((value) => value || 0),
        fora: (comparison?.campaignTotalsForaPeriodoOficial || []).map((value) => value || 0),
      };
    }

    const scope = getScopeDetail(effectiveKey);
    const official = getPeriodoScopedDetail(effectiveKey, true);
    const fora = getPeriodoScopedDetail(effectiveKey, false);
    return {
      labels: [scope?.campaignName || effectiveKey],
      official: [official?.summary?.totalPaidAmount || 0],
      fora: [fora?.summary?.totalPaidAmount || 0],
    };
  }

  function renderFoodBankTable(rows) {
    const tbody = document.getElementById('foodBankTableBody');
    if (!tbody) {
      return;
    }

    tbody.innerHTML = (rows || [])
      .map(
        (r) =>
          '<tr><td>' +
          escapeHtml(r.foodBankName) +
          '</td><td>' +
          fmtCurrency(r.paidAmount) +
          '</td><td>' +
          r.paidCount +
          '</td><td>' +
          (r.productUnits || 0).toLocaleString('pt-PT') +
          '</td><td>' +
          fmtPercent(r.sharePercent) +
          '</td></tr>',
      )
      .join('');
  }

  function renderProductTable(rows) {
    const tbody = document.getElementById('productTableBody');
    if (!tbody) {
      return;
    }

    tbody.innerHTML = (rows || [])
      .map(
        (r) =>
          '<tr><td>' +
          escapeHtml(r.productName) +
          '</td><td>' +
          escapeHtml(r.unitOfMeasure || '') +
          '</td><td>' +
          (r.quantity || 0).toLocaleString('pt-PT') +
          '</td><td>' +
          fmtCurrency(r.value) +
          '</td><td>' +
          fmtPercent(r.sharePercent) +
          '</td></tr>',
      )
      .join('');
  }

  function renderPaymentTable(rows) {
    const tbody = document.getElementById('paymentTableBody');
    if (!tbody) {
      return;
    }

    tbody.innerHTML = (rows || [])
      .map(
        (r) =>
          '<tr><td>' +
          escapeHtml(r.paymentTypeLabel) +
          '</td><td>' +
          fmtCurrency(r.paidAmount) +
          '</td><td>' +
          r.paidCount +
          '</td><td>' +
          fmtCurrency(r.averagePaidAmount) +
          '</td><td>' +
          fmtCurrency(r.maxPaidAmount) +
          '</td><td>' +
          fmtPercent(r.sharePercent) +
          '</td></tr>',
      )
      .join('');
  }

  function renderCampaignTable(rows) {
    const tbody = document.getElementById('campaignTableBody');
    if (!tbody) {
      return;
    }

    tbody.innerHTML = (rows || [])
      .map(
        (r) =>
          '<tr><td>' +
          escapeHtml(r.campaignName) +
          '</td><td>' +
          fmtCurrency(r.paidAmount) +
          '</td><td>' +
          r.paidCount +
          '</td><td>' +
          r.pendingCount +
          '</td><td>' +
          fmtCurrency(r.averagePaidAmount) +
          '</td><td>' +
          fmtCurrency(r.medianPaidAmount) +
          '</td><td>' +
          (r.distinctDonorCount || 0).toLocaleString('pt-PT') +
          '</td><td>' +
          fmtPercent(r.conversionPercent) +
          '</td></tr>',
      )
      .join('');
  }

  function updateKpiGrid(summary, campaignKey) {
    const grid = document.getElementById('kpiGrid');
    if (!grid || !summary) {
      return;
    }

    const scope = getScopeDetail(campaignKey);
    const official = getPeriodoScopedDetail(campaignKey, true);
    const fora = getPeriodoScopedDetail(campaignKey, false);
    const totalPaid = scope?.summary?.totalPaidAmount ?? summary.totalPaidAmount;
    const officialPaid = official?.summary?.totalPaidAmount ?? 0;
    const foraPaid = fora?.summary?.totalPaidAmount ?? 0;

    grid.innerHTML =
      '<article class="kpi"><h3>Total doado</h3><p class="kpi-value">' +
      fmtCurrency(totalPaid) +
      '</p><p class="kpi-hint">Receita confirmada no âmbito da campanha</p></article>' +
      '<article class="kpi"><h3>Total período oficial</h3><p class="kpi-value">' +
      fmtCurrency(officialPaid) +
      '</p><p class="kpi-hint">Doações com Período oficial = sim</p></article>' +
      '<article class="kpi"><h3>Total fora do período oficial</h3><p class="kpi-value">' +
      fmtCurrency(foraPaid) +
      '</p><p class="kpi-hint">Doações com Período oficial = não</p></article>' +
      '<article class="kpi"><h3>Doações concretizadas</h3><p class="kpi-value">' +
      summary.paidDonationCount +
      '</p><p class="kpi-hint">Doação média ' +
      fmtCurrency(summary.averagePaidAmount) +
      '</p></article>' +
      '<article class="kpi"><h3>Taxa de conversão</h3><p class="kpi-value">' +
      fmtPercent(summary.paymentConversionPercent) +
      '</p><p class="kpi-hint">' +
      summary.pendingDonationCount +
      ' pendentes · ' +
      summary.failedDonationCount +
      ' com erro</p></article>' +
      '<article class="kpi"><h3>Unidades de produto</h3><p class="kpi-value">' +
      (summary.totalProductUnits || 0).toLocaleString('pt-PT') +
      '</p><p class="kpi-hint">Valor catálogo ' +
      fmtCurrency(summary.totalProductValue) +
      '</p></article>' +
      '<article class="kpi"><h3>Bancos alimentares</h3><p class="kpi-value">' +
      summary.activeFoodBankCount +
      '</p><p class="kpi-hint">Com doações confirmadas</p></article>';
  }

  function updatePaymentKpi(summary) {
    const grid = document.getElementById('paymentKpiGrid');
    if (!grid || !summary) {
      return;
    }

    grid.innerHTML =
      '<article class="kpi"><h3>Maior doação (global)</h3><p class="kpi-value">' +
      fmtCurrency(summary.maxSingleDonation) +
      '</p><p class="kpi-hint">Valor máximo entre doações concretizadas</p></article>';
  }

  function updateTimingKpi(temporal) {
    const grid = document.getElementById('timingKpiGrid');
    if (!grid || !temporal) {
      return;
    }

    grid.innerHTML =
      '<article class="kpi"><h3>Hora com mais doações</h3><p class="kpi-value">' +
      escapeHtml(temporal.peakHourLabel || '—') +
      '</p><p class="kpi-hint">' +
      (temporal.peakHourCount || 0).toLocaleString('pt-PT') +
      ' doações concretizadas</p></article>' +
      '<article class="kpi"><h3>Dia com mais doações</h3><p class="kpi-value">' +
      escapeHtml(temporal.peakDayLabel || '—') +
      '</p><p class="kpi-hint">' +
      (temporal.peakDayCount || 0).toLocaleString('pt-PT') +
      ' doações concretizadas</p></article>';
  }

  function getCampaignDetailsList(periodoKey) {
    const effectivePeriodoKey = normalizePeriodoKey(periodoKey ?? getPeriodoOficialKey());
    if (effectivePeriodoKey === 'true') {
      return payload?.campaignsPeriodoOficial || [];
    }

    if (effectivePeriodoKey === 'false') {
      return payload?.campaignsForaPeriodoOficial || [];
    }

    return payload?.campaigns || [];
  }

  function campaignRowsFromPayload(periodoKey) {
    return getCampaignDetailsList(periodoKey).map((campaign) => campaignRowFromDetail(campaign));
  }

  function campaignRowFromDetail(detail) {
    return {
      campaignName: detail.campaignName,
      paidAmount: detail.summary?.totalPaidAmount || 0,
      paidCount: detail.summary?.paidDonationCount || 0,
      pendingCount: detail.pendingCount || 0,
      averagePaidAmount: detail.summary?.averagePaidAmount || 0,
      medianPaidAmount: detail.medianPaidAmount || 0,
      distinctDonorCount: detail.distinctDonorCount || 0,
      conversionPercent: detail.conversionPercent || 0,
    };
  }

  function updateIndexPage(detail, campaignKey) {
    updateKpiGrid(detail.summary, campaignKey);

    const daily = detail.dailyTrend || [];
    updateLineChart(
      'dailyChart',
      daily.map((d) => fmtDailyLabel(d.date)),
      daily.map((d) => d.paidAmount || 0),
      '€ doados',
    );

    const statuses = detail.paymentStatuses || [];
    updateSingleDatasetChart(
      'statusChart',
      statuses.map((s) => s.statusLabel),
      statuses.map((s) => s.count || 0),
    );
  }

  function updateFoodBanksPage(detail, key) {
    const intro = document.getElementById('foodBankIntro');
    if (intro) {
      intro.textContent =
        key === ALL
          ? 'Distribuição geográfica das doações confirmadas.'
          : 'Doações confirmadas na campanha ' + detail.campaignName + '.';
    }

    const rows = detail.foodBanks || [];
    const top = rows.slice(0, 15);
    renderFoodBankTable(rows);
    updateFoodBankAmountChart(key, top);
    updateSingleDatasetChart(
      'fbShareChart',
      top.map((r) => r.foodBankName),
      top.map((r) => r.sharePercent || 0),
    );
  }

  function syncProductsFoodBankFilterOptions() {
    const select = document.getElementById('foodBankFilter');
    const foodBanks = payload?.all?.foodBanks || [];
    if (!select) {
      return getFoodBankKey();
    }

    const optionKeys = foodBanks.map((bank) => String(bank.foodBankId));
    let currentKey = getFoodBankKey();

    select.innerHTML = '';
    const allOption = document.createElement('option');
    allOption.value = FOOD_BANK_ALL;
    allOption.textContent = 'Todos os bancos alimentares';
    select.appendChild(allOption);
    foodBanks.forEach((bank) => {
      const element = document.createElement('option');
      element.value = String(bank.foodBankId);
      element.textContent = bank.foodBankName;
      select.appendChild(element);
    });

    if (currentKey !== FOOD_BANK_ALL && !optionKeys.includes(currentKey)) {
      currentKey = FOOD_BANK_ALL;
      const url = new URL(window.location.href);
      url.searchParams.delete('foodBank');
      window.history.replaceState({}, '', url.pathname + url.search);
    }

    select.value = currentKey;
    return currentKey;
  }

  function updateProductsPage(detail, key) {
    const intro = document.getElementById('productIntro');
    if (intro) {
      intro.textContent = 'Produtos doados (doações confirmadas).';
    }

    const foodBankKey = syncProductsFoodBankFilterOptions();
    const foodBank = (payload?.all?.foodBanks || []).find(
      (row) => String(row.foodBankId) === foodBankKey,
    );
    const summary = document.getElementById('productFilterSummary');
    if (summary) {
      const campaignName = key === ALL ? 'Todas as campanhas' : detail.campaignName;
      const foodBankName = foodBankKey === FOOD_BANK_ALL
        ? 'Todos os bancos alimentares'
        : (foodBank?.foodBankName || 'Banco alimentar selecionado');
      const periodoKey = getPeriodoOficialKey();
      const periodoName = periodoKey === 'true'
        ? 'Período oficial'
        : periodoKey === 'false'
          ? 'Fora do período oficial'
          : 'Todas as doações';
      summary.textContent =
        'Campanha: ' + campaignName +
        ' · Banco alimentar: ' + foodBankName +
        ' · Período: ' + periodoName;
    }

    let rows = detail.products || [];
    if (foodBankKey !== FOOD_BANK_ALL) {
      const selectedFoodBank = (detail.foodBankProducts || []).find(
        (row) => String(row.foodBankId) === foodBankKey,
      );
      rows = selectedFoodBank?.products || [];
    }
    const top = rows.slice(0, 15);
    renderProductTable(rows);
    updateSingleDatasetChart(
      'productChart',
      top.map((r) => r.productName),
      top.map((r) => r.quantity || 0),
    );
  }

  function getCampaignDonationStats(key) {
    const effectiveKey = normalizeKey(key);
    if (effectiveKey === ALL) {
      const comparison = getComparison();
      return {
        labels: comparison?.campaignLabels || [],
        averages: (comparison?.campaignAverageDonations || []).map((value) => value || 0),
        maximums: (comparison?.campaignMaxDonations || []).map((value) => value || 0),
      };
    }

    const detail = getDetail(effectiveKey);
    if (!detail) {
      return { labels: [], averages: [], maximums: [] };
    }

    return {
      labels: [detail.campaignName],
      averages: [detail.summary?.averagePaidAmount || 0],
      maximums: [detail.summary?.maxSingleDonation || 0],
    };
  }

  function updateCampaignDonationStatsChart(key) {
    const stats = getCampaignDonationStats(key);
    updateSingleDatasetChart('payCampaignAvgChart', stats.labels, stats.averages);
    updateSingleDatasetChart('payCampaignMaxChart', stats.labels, stats.maximums);
  }

  function updatePaymentsPage(detail, key) {
    updatePaymentKpi(detail.summary);

    const payments = detail.payments || [];
    renderPaymentTable(payments);
    updateSingleDatasetChart(
      'payAmountChart',
      payments.map((p) => p.paymentTypeLabel),
      payments.map((p) => p.paidAmount || 0),
    );
    updateSingleDatasetChart(
      'payAvgChart',
      payments.map((p) => p.paymentTypeLabel),
      payments.map((p) => p.averagePaidAmount || 0),
    );
    updateSingleDatasetChart(
      'payMaxChart',
      payments.map((p) => p.paymentTypeLabel),
      payments.map((p) => p.maxPaidAmount || 0),
    );
    updateCampaignDonationStatsChart(key);
  }

  function updateTimingPage(detail) {
    const temporal = detail.temporalAnalysis;
    if (!temporal) {
      return;
    }

    updateTimingKpi(temporal);

    const hourly = temporal.hourlyDistribution || [];
    updateLineChart(
      'hourCountChart',
      hourly.map((h) => h.hourLabel),
      hourly.map((h) => h.paidCount || 0),
      'Doações',
    );
    updateLineChart(
      'hourAmountChart',
      hourly.map((h) => h.hourLabel),
      hourly.map((h) => h.paidAmount || 0),
      '€ doados',
    );

    const weekday = temporal.weekdayDistribution || [];
    updateLineChart(
      'weekdayCountChart',
      weekday.map((d) => d.dayLabel),
      weekday.map((d) => d.paidCount || 0),
      'Doações',
    );
    updateLineChart(
      'weekdayAmountChart',
      weekday.map((d) => d.dayLabel),
      weekday.map((d) => d.paidAmount || 0),
      '€ doados',
    );
  }

  function updateCampaignsPage(detail, key) {
    const rows = key === ALL ? campaignRowsFromPayload() : [campaignRowFromDetail(detail)];
    renderCampaignTable(rows);

    const chartData = getCampaignChartPeriodoData(key);
    updateStackedHorizontalBarChart('campaignChart', chartData.labels, [
      { label: 'Período oficial', data: chartData.official },
      { label: 'Fora do período oficial', data: chartData.fora },
    ]);
  }

  function getDonorsCrossTabCampaigns(rows) {
    const campaigns = [];
    const seen = new Set();
    (rows || []).forEach((row) => {
      const key = row.campaignKey || '';
      if (seen.has(key)) {
        return;
      }

      seen.add(key);
      campaigns.push({ key: key, name: row.campaignName || key });
    });

    return campaigns.sort((a, b) => (a.name || '').localeCompare(b.name || '', 'pt-PT'));
  }

  function getDonorsCrossTabFoodBanks(rows) {
    const totalsByBank = new Map();
    (rows || []).forEach((row) => {
      const bankId = row.foodBankId ?? row.foodBankName;
      const current = totalsByBank.get(bankId) || {
        id: row.foodBankId,
        name: row.foodBankName || '(não atribuído)',
        total: 0,
      };
      current.total += row.distinctDonorCount || 0;
      totalsByBank.set(bankId, current);
    });

    return Array.from(totalsByBank.values()).sort((a, b) => {
      if (b.total !== a.total) {
        return b.total - a.total;
      }

      return (a.name || '').localeCompare(b.name || '', 'pt-PT');
    });
  }

  function buildDonorsCrossTabHeadHtml(rows) {
    const campaigns = getDonorsCrossTabCampaigns(rows);
    let html = '<tr><th scope="col">Banco alimentar</th>';
    campaigns.forEach((campaign) => {
      html += '<th scope="col">' + escapeHtml(campaign.name) + '</th>';
    });
    html += '<th scope="col">Total</th></tr>';
    return html;
  }

  function buildDonorsCrossTabBodyHtml(rows) {
    const campaigns = getDonorsCrossTabCampaigns(rows);
    const foodBanks = getDonorsCrossTabFoodBanks(rows);
    if (campaigns.length === 0 || foodBanks.length === 0) {
      return '';
    }

    const lookup = new Map();
    (rows || []).forEach((row) => {
      lookup.set((row.campaignKey || '') + '|' + row.foodBankId, row.distinctDonorCount || 0);
    });

    const columnTotals = campaigns.map(() => 0);
    let bodyHtml = '';

    foodBanks.forEach((foodBank) => {
      let rowTotal = 0;
      bodyHtml += '<tr><th scope="row">' + escapeHtml(foodBank.name) + '</th>';
      campaigns.forEach((campaign, columnIndex) => {
        const cellValue = lookup.get(campaign.key + '|' + foodBank.id) || 0;
        rowTotal += cellValue;
        columnTotals[columnIndex] += cellValue;
        bodyHtml += '<td>' + cellValue.toLocaleString('pt-PT') + '</td>';
      });
      bodyHtml += '<td><strong>' + rowTotal.toLocaleString('pt-PT') + '</strong></td></tr>';
    });

    let grandTotal = 0;
    bodyHtml += '<tr><th scope="row">Total</th>';
    columnTotals.forEach((columnTotal) => {
      grandTotal += columnTotal;
      bodyHtml += '<td><strong>' + columnTotal.toLocaleString('pt-PT') + '</strong></td>';
    });
    bodyHtml += '<td><strong>' + grandTotal.toLocaleString('pt-PT') + '</strong></td></tr>';
    return bodyHtml;
  }

  function renderDonorsCrossTab(rows) {
    const thead = document.getElementById('donorsTableHead');
    const tbody = document.getElementById('donorsTableBody');
    if (!thead || !tbody) {
      return;
    }

    thead.innerHTML = buildDonorsCrossTabHeadHtml(rows);
    tbody.innerHTML = buildDonorsCrossTabBodyHtml(rows);
  }

  function buildDonorsChartData(rows) {
    const campaigns = getDonorsCrossTabCampaigns(rows);
    const foodBanks = getDonorsCrossTabFoodBanks(rows);
    const lookup = new Map();
    (rows || []).forEach((row) => {
      lookup.set((row.campaignKey || '') + '|' + row.foodBankId, row.distinctDonorCount || 0);
    });

    return {
      labels: campaigns.map((campaign) => campaign.name),
      datasets: foodBanks.map((foodBank, index) => {
        const color = CHART_PALETTE[index % CHART_PALETTE.length];
        return {
          label: foodBank.name,
          data: campaigns.map((campaign) => lookup.get(campaign.key + '|' + foodBank.id) || 0),
          borderColor: color,
          backgroundColor: color,
          tension: 0.2,
          fill: false,
        };
      }),
    };
  }

  function updateDonorsChart(rows) {
    const chart = getChart('donorsChart');
    if (!chart) {
      return;
    }

    const chartData = buildDonorsChartData(rows);
    chart.data.labels = chartData.labels;
    chart.data.datasets = chartData.datasets;
    chart.update();
  }

  function filterDonorsRowsByFoodBank(rows, foodBankKey) {
    if (foodBankKey === FOOD_BANK_ALL) {
      return rows || [];
    }

    const bankId = parseInt(foodBankKey, 10);
    if (Number.isNaN(bankId)) {
      return rows || [];
    }

    return (rows || []).filter((row) => row.foodBankId === bankId);
  }

  function syncDonorsFoodBankFilterOptions(donorRows) {
    const select = document.getElementById('foodBankFilter');
    if (!select) {
      return getFoodBankKey();
    }

    const foodBanks = getDonorsCrossTabFoodBanks(donorRows);
    const optionKeys = foodBanks.map((bank) => String(bank.id));
    let currentKey = getFoodBankKey();

    select.innerHTML = '';
    const allOption = document.createElement('option');
    allOption.value = FOOD_BANK_ALL;
    allOption.textContent = 'Todos os bancos alimentares';
    select.appendChild(allOption);
    foodBanks.forEach((bank) => {
      const element = document.createElement('option');
      element.value = String(bank.id);
      element.textContent = bank.name;
      select.appendChild(element);
    });

    if (currentKey !== FOOD_BANK_ALL && !optionKeys.includes(currentKey)) {
      currentKey = FOOD_BANK_ALL;
      const url = new URL(window.location.href);
      url.searchParams.delete('foodBank');
      window.history.replaceState({}, '', url.pathname + url.search);
    }

    select.value = currentKey;
    return currentKey;
  }

  function buildDonorsIntroText(detail, campaignKey, foodBankKey, foodBankName) {
    const scopedByCampaign = campaignKey !== ALL;
    const scopedByFoodBank = foodBankKey !== FOOD_BANK_ALL;

    if (scopedByCampaign && scopedByFoodBank) {
      return (
        'Doadores distintos com doações confirmadas na campanha ' +
        detail.campaignName +
        ', no banco alimentar ' +
        foodBankName +
        '.'
      );
    }

    if (scopedByCampaign) {
      return (
        'Doadores distintos com doações confirmadas na campanha ' +
        detail.campaignName +
        ', por banco alimentar.'
      );
    }

    if (scopedByFoodBank) {
      return (
        'Doadores distintos com doações confirmadas no banco alimentar ' +
        foodBankName +
        ', por campanha.'
      );
    }

    return 'Tabela cruzada de doadores distintos com doações confirmadas (bancos alimentares × campanhas).';
  }

  function updateDonorsPage(detail, key) {
    const allDonorRows = detail.donors || [];
    const foodBankKey = syncDonorsFoodBankFilterOptions(allDonorRows);
    const donorRows = filterDonorsRowsByFoodBank(allDonorRows, foodBankKey);
    const foodBankName =
      foodBankKey === FOOD_BANK_ALL
        ? ''
        : getDonorsCrossTabFoodBanks(allDonorRows).find((bank) => String(bank.id) === foodBankKey)?.name || '';

    const intro = document.getElementById('donorsIntro');
    if (intro) {
      intro.textContent = buildDonorsIntroText(detail, key, foodBankKey, foodBankName);
    }

    renderDonorsCrossTab(donorRows);
    updateDonorsChart(donorRows);
  }

  function updateSubscriptionKpiGrid(subscriptions, campaignKey) {
    const grid = document.getElementById('subscriptionKpiGrid');
    if (!grid || !subscriptions) {
      return;
    }

    const listUrl = buildSubscriptionListUrl(campaignKey, { page: 1 });
    grid.innerHTML =
      '<article class="kpi"><h3>Total via subscrições (doado)</h3><p class="kpi-value">' +
      fmtCurrency(subscriptions.totalPaidAmount) +
      '</p><p class="kpi-hint">Apenas doações com pagamento confirmado</p></article>' +
      '<article class="kpi"><h3>Subscrições</h3><p class="kpi-value"><a href="' +
      escapeHtml(listUrl) +
      '">' +
      (subscriptions.subscriptionCount || 0).toLocaleString('pt-PT') +
      '</a></p><p class="kpi-hint">Subscrições com doações associadas</p></article>' +
      '<article class="kpi"><h3>Doações concretizadas</h3><p class="kpi-value">' +
      (subscriptions.paidDonationCount || 0).toLocaleString('pt-PT') +
      '</p><p class="kpi-hint">Doações de subscrição confirmadas</p></article>';
  }

  function renderSubscriptionStatusTable(rows, campaignKey) {
    const tbody = document.getElementById('subscriptionStatusTableBody');
    if (!tbody) {
      return;
    }

    tbody.innerHTML = (rows || [])
      .map((r) => {
        const listUrl = buildSubscriptionListUrl(campaignKey, {
          status: r.statusKey || '',
          page: 1,
        });
        return (
          '<tr><td>' +
          escapeHtml(r.statusLabel) +
          '</td><td><a href="' +
          escapeHtml(listUrl) +
          '">' +
          (r.count || 0).toLocaleString('pt-PT') +
          '</a></td><td>' +
          fmtPercent(r.sharePercent) +
          '</td></tr>'
        );
      })
      .join('');
  }

  function renderSubscriptionForecastPeriod(subscriptions) {
    const element = document.getElementById('subscriptionForecastPeriod');
    if (!element || !subscriptions) {
      return;
    }

    if (!subscriptions.forecastPeriodStart || !subscriptions.forecastPeriodEnd) {
      element.textContent = '';
      return;
    }

    element.textContent =
      'Previsão para subscrições ativas até ' +
      fmtDate(subscriptions.forecastPeriodEnd) +
      ' (desde ' +
      fmtDate(subscriptions.forecastPeriodStart) +
      ').';
  }

  function frequencyFilterValue(frequencyLabel) {
    if (!frequencyLabel || frequencyLabel === '(sem frequência)') {
      return NO_FREQUENCY;
    }

    return frequencyLabel;
  }

  function renderSubscriptionFrequencyTable(rows, campaignKey) {
    const tbody = document.getElementById('subscriptionFrequencyTableBody');
    if (!tbody) {
      return;
    }

    tbody.innerHTML = (rows || [])
      .map((r) => {
        const listUrl = buildSubscriptionListUrl(campaignKey, {
          frequency: frequencyFilterValue(r.frequencyLabel),
          page: 1,
        });
        return (
          '<tr><td>' +
          escapeHtml(r.frequencyLabel) +
          '</td><td><a href="' +
          escapeHtml(listUrl) +
          '">' +
          (r.subscriptionCount || 0).toLocaleString('pt-PT') +
          '</a></td><td>' +
          fmtPercent(r.subscriptionSharePercent) +
          '</td><td>' +
          fmtCurrency(r.totalPaidAmount) +
          '</td><td>' +
          fmtCurrency(r.averageDonationAmount) +
          '</td><td>' +
          fmtCurrency(r.expectedUpcomingAmount) +
          '</td></tr>'
        );
      })
      .join('');
  }

  function filterSubscriptionRows(rows, filters) {
    return (rows || []).filter((row) => {
      if (filters.status && row.statusKey !== filters.status) {
        return false;
      }

      if (filters.frequency) {
        const rowFrequency = row.frequencyKey || NO_FREQUENCY;
        if (rowFrequency !== filters.frequency) {
          return false;
        }
      }

      return true;
    });
  }

  function renderSubscriptionListTable(rows) {
    const tbody = document.getElementById('subscriptionListTableBody');
    if (!tbody) {
      return;
    }

    if (!rows.length) {
      tbody.innerHTML = '<tr><td colspan="5">Não foram encontradas subscrições com os filtros selecionados.</td></tr>';
      return;
    }

    tbody.innerHTML = rows
      .map(
        (r) =>
          '<tr><td>' +
          escapeHtml(r.statusLabel) +
          '</td><td>' +
          escapeHtml(r.frequency || '—') +
          '</td><td>' +
          fmtDate(r.created) +
          '</td><td>' +
          (r.paidDonationCount || 0).toLocaleString('pt-PT') +
          '</td><td>' +
          fmtCurrency(r.totalPaidAmount) +
          '</td></tr>',
      )
      .join('');
  }

  function renderSubscriptionListPagination(totalItems, filters, campaignKey) {
    const nav = document.getElementById('subscriptionListPagination');
    if (!nav) {
      return;
    }

    const totalPages = Math.max(1, Math.ceil(totalItems / SUBSCRIPTION_PAGE_SIZE));
    const currentPage = Math.min(filters.page, totalPages);
    const parts = [];
    const baseFilters = { status: filters.status, frequency: filters.frequency };

    if (currentPage > 1) {
      parts.push(
        '<a href="' +
          escapeHtml(buildSubscriptionListUrl(campaignKey, { ...baseFilters, page: currentPage - 1 })) +
          '" data-page="' +
          (currentPage - 1) +
          '">Anterior</a>',
      );
    } else {
      parts.push('<span class="disabled">Anterior</span>');
    }

    const windowSize = 5;
    let startPage = Math.max(1, currentPage - Math.floor(windowSize / 2));
    let endPage = Math.min(totalPages, startPage + windowSize - 1);
    startPage = Math.max(1, endPage - windowSize + 1);

    for (let page = startPage; page <= endPage; page += 1) {
      if (page === currentPage) {
        parts.push('<span class="active">' + page + '</span>');
      } else {
        parts.push(
          '<a href="' +
            escapeHtml(buildSubscriptionListUrl(campaignKey, { ...baseFilters, page })) +
            '" data-page="' +
            page +
            '">' +
            page +
            '</a>',
        );
      }
    }

    if (currentPage < totalPages) {
      parts.push(
        '<a href="' +
          escapeHtml(buildSubscriptionListUrl(campaignKey, { ...baseFilters, page: currentPage + 1 })) +
          '" data-page="' +
          (currentPage + 1) +
          '">Seguinte</a>',
      );
    } else {
      parts.push('<span class="disabled">Seguinte</span>');
    }

    const startItem = totalItems === 0 ? 0 : (currentPage - 1) * SUBSCRIPTION_PAGE_SIZE + 1;
    const endItem = Math.min(currentPage * SUBSCRIPTION_PAGE_SIZE, totalItems);
    parts.push(
      '<span class="summary">A mostrar ' +
        startItem +
        '–' +
        endItem +
        ' de ' +
        totalItems.toLocaleString('pt-PT') +
        '</span>',
    );

    nav.innerHTML = parts.join('');
    nav.querySelectorAll('a[data-page]').forEach((link) => {
      link.addEventListener('click', (event) => {
        event.preventDefault();
        const page = parseInt(link.getAttribute('data-page') || '1', 10) || 1;
        setSubscriptionListFilters({ ...filters, page });
      });
    });
  }

  function updateSubscriptionListPage(detail, campaignKey) {
    const subscriptions = detail.subscriptions;
    const filters = getSubscriptionListFilters();
    const intro = document.getElementById('subscriptionListIntro');
    if (intro) {
      intro.textContent =
        campaignKey === ALL
          ? 'Todas as subscrições com doações associadas (todas as campanhas).'
          : 'Subscrições com doações associadas na campanha ' + detail.campaignName + '.';
    }

    const summary = document.getElementById('subscriptionListFilterSummary');
    if (summary) {
      const parts = [];
      if (filters.status) {
        const statusRow = (subscriptions?.statusBreakdown || []).find((row) => row.statusKey === filters.status);
        parts.push('Estado: ' + (statusRow?.statusLabel || filters.status));
      }

      if (filters.frequency) {
        const frequencyLabel =
          filters.frequency === NO_FREQUENCY
            ? '(sem frequência)'
            : (subscriptions?.frequencyBreakdown || []).find((row) => frequencyFilterValue(row.frequencyLabel) === filters.frequency)
                ?.frequencyLabel || filters.frequency;
        parts.push('Frequência: ' + frequencyLabel);
      }

      summary.textContent = parts.length ? parts.join(' · ') : 'Sem filtros de estado ou frequência.';
    }

    const backLink = document.getElementById('subscriptionListBackLink');
    if (backLink) {
      const url = new URL('subscriptions.html', window.location.href);
      if (campaignKey !== ALL) {
        url.searchParams.set('campaign', campaignKey);
      }

      backLink.href = url.pathname + url.search;
    }

    const clearFilters = document.getElementById('subscriptionListClearFilters');
    if (clearFilters) {
      clearFilters.href = buildSubscriptionListUrl(campaignKey, { page: 1 });
    }

    if (!subscriptions) {
      renderSubscriptionListTable([]);
      renderSubscriptionListPagination(0, filters, campaignKey);
      return;
    }

    const filteredRows = filterSubscriptionRows(subscriptions.subscriptions, filters);
    const totalPages = Math.max(1, Math.ceil(filteredRows.length / SUBSCRIPTION_PAGE_SIZE));
    const currentPage = Math.min(filters.page, totalPages);
    if (currentPage !== filters.page) {
      setSubscriptionListFilters({ ...filters, page: currentPage });
      return;
    }

    const pageRows = filteredRows.slice(
      (currentPage - 1) * SUBSCRIPTION_PAGE_SIZE,
      currentPage * SUBSCRIPTION_PAGE_SIZE,
    );
    renderSubscriptionListTable(pageRows);
    renderSubscriptionListPagination(filteredRows.length, { ...filters, page: currentPage }, campaignKey);
  }

  function updateUserLoginsPage(detail, key) {
    const userLogins = detail.userLogins;
    const intro = document.getElementById('userLoginIntro');
    if (intro) {
      intro.textContent =
        key === ALL
          ? 'Inícios de sessão e registos por fornecedor de autenticação (todas as campanhas).'
          : 'Inícios de sessão e registos na campanha ' + detail.campaignName + '.';
    }

    if (!userLogins) {
      return;
    }

    const kpiGrid = document.getElementById('userLoginKpiGrid');
    if (kpiGrid) {
      const values = kpiGrid.querySelectorAll('.kpi-value');
      if (values.length >= 2) {
        values[0].textContent = (userLogins.totalLogins || 0).toLocaleString('pt-PT');
        values[1].textContent = (userLogins.totalRegisteredUsers || 0).toLocaleString('pt-PT');
      }
    }

    const rows = userLogins.providers || [];
    const tableBody = document.getElementById('userLoginTableBody');
    if (tableBody) {
      tableBody.innerHTML = rows
        .map(
          (row) =>
            '<tr><td>' +
            escapeHtml(row.providerDisplayName) +
            '</td><td>' +
            (row.loginCount || 0).toLocaleString('pt-PT') +
            '</td><td>' +
            (row.registeredUserCount || 0).toLocaleString('pt-PT') +
            '</td></tr>',
        )
        .join('');
    }

    updateSingleDatasetChart(
      'userLoginCountChart',
      rows.map((r) => r.providerDisplayName),
      rows.map((r) => r.loginCount || 0),
    );
    updateSingleDatasetChart(
      'userRegistrationCountChart',
      rows.map((r) => r.providerDisplayName),
      rows.map((r) => r.registeredUserCount || 0),
    );
  }

  function updateSubscriptionsPage(detail, key) {
    updateCampaignCountCharts();

    const subscriptions = detail.subscriptions;
    const intro = document.getElementById('subscriptionIntro');
    if (intro) {
      intro.textContent =
        key === ALL
          ? 'Doações recorrentes e respetivo desempenho (todas as campanhas).'
          : 'Doações recorrentes na campanha ' + detail.campaignName + '.';
    }

    if (!subscriptions) {
      return;
    }

    updateSubscriptionKpiGrid(subscriptions, key);

    const statusRows = subscriptions.statusBreakdown || [];
    const frequencyRows = subscriptions.frequencyBreakdown || [];
    renderSubscriptionForecastPeriod(subscriptions);
    renderSubscriptionStatusTable(statusRows, key);
    renderSubscriptionFrequencyTable(frequencyRows, key);
    updateSingleDatasetChart(
      'subscriptionStatusChart',
      statusRows.map((r) => r.statusLabel),
      statusRows.map((r) => r.count || 0),
    );
    updateSingleDatasetChart(
      'subscriptionFrequencyCountChart',
      frequencyRows.map((r) => r.frequencyLabel),
      frequencyRows.map((r) => r.subscriptionCount || 0),
    );
    updateSingleDatasetChart(
      'subscriptionFrequencyAmountChart',
      frequencyRows.map((r) => r.frequencyLabel),
      frequencyRows.map((r) => r.totalPaidAmount || 0),
    );
  }

  function updateCampaignCountCharts() {
    const comparison = getComparison();
    if (!comparison) {
      return;
    }

    const labels = comparison.campaignLabels || [];
    const subscriptionChart = getChart('campaignSubscriptionCountChart');
    if (subscriptionChart) {
      subscriptionChart.data.labels = labels;
      const stackedDatasets = comparison.subscriptionCountByStatusSeries || [];
      stackedDatasets.forEach((series, index) => {
        if (subscriptionChart.data.datasets[index]) {
          subscriptionChart.data.datasets[index].data = (series.values || []).map((value) => value || 0);
        }
      });

      const totalDataset = subscriptionChart.data.datasets[stackedDatasets.length];
      if (totalDataset) {
        totalDataset.data = (comparison.campaignSubscriptionCounts || []).map((value) => value || 0);
      }

      subscriptionChart.update();
    }

    const donationChart = getChart('campaignDonationCountChart');
    if (donationChart) {
      donationChart.data.labels = labels;
      const stackedDatasets = comparison.donationCountByStatusSeries || [];
      stackedDatasets.forEach((series, index) => {
        if (donationChart.data.datasets[index]) {
          donationChart.data.datasets[index].data = (series.values || []).map((value) => value || 0);
        }
      });

      const totalDataset = donationChart.data.datasets[stackedDatasets.length];
      if (totalDataset) {
        totalDataset.data = (comparison.campaignDonationCounts || []).map((value) => value || 0);
      }

      donationChart.update();
    }
  }

  function updateCampaignEvolutionPage() {
    const comparison = getComparison();
    const fullComparison = payload?.comparison;
    if (!comparison) {
      return;
    }

    const labels = comparison.campaignLabels || [];
    updateSingleDatasetChart(
      'campaignTotalsChart',
      labels,
      (comparison.campaignTotals || []).map((value) => value || 0),
    );

    if (fullComparison) {
      updateMultiDatasetBarChart('campaignPeriodoTotalsChart', fullComparison.campaignLabels || [], [
        {
          label: 'Período oficial',
          data: (fullComparison.campaignTotalsPeriodoOficial || []).map((value) => value || 0),
        },
        {
          label: 'Fora do período oficial',
          data: (fullComparison.campaignTotalsForaPeriodoOficial || []).map((value) => value || 0),
        },
      ]);
    }

    const statsChart = getChart('donationStatsChart');
    if (statsChart) {
      statsChart.data.labels = labels;
      const datasets = statsChart.data.datasets;
      if (datasets[0]) {
        datasets[0].data = (comparison.campaignAverageDonations || []).map((value) => value || 0);
      }

      if (datasets[1]) {
        datasets[1].data = (comparison.campaignMedianDonations || []).map((value) => value || 0);
      }

      if (datasets[2]) {
        datasets[2].data = (comparison.campaignMinDonations || []).map((value) => value || 0);
      }

      statsChart.update();
    }

    updateSingleDatasetChart(
      'donationMaxChart',
      labels,
      (comparison.campaignMaxDonations || []).map((value) => value || 0),
    );

    const bankChart = getChart('bankEvolutionChart');
    if (bankChart && Array.isArray(comparison.foodBankAmountSeries)) {
      bankChart.data.labels = labels;
      comparison.foodBankAmountSeries.forEach((series, index) => {
        if (bankChart.data.datasets[index]) {
          bankChart.data.datasets[index].data = (series.values || []).map((value) => value || 0);
        }
      });
      bankChart.update();
    }

    const productChart = getChart('productEvolutionChart');
    if (productChart && Array.isArray(comparison.productUnitSeries)) {
      productChart.data.labels = labels;
      comparison.productUnitSeries.forEach((series, index) => {
        if (productChart.data.datasets[index]) {
          productChart.data.datasets[index].data = (series.values || []).map((value) => value || 0);
        }
      });
      productChart.update();
    }

  }

  function updateHeader(detail, key) {
    const subtitle = document.getElementById('reportSubtitle');
    const meta = document.getElementById('reportMeta');
    if (subtitle) {
      subtitle.textContent = key === ALL ? 'Todas as campanhas' : detail.campaignName;
    }

    if (meta && detail.periodStart) {
      meta.textContent =
        'Período: ' +
        fmtDate(detail.periodStart) +
        ' – ' +
        fmtDate(detail.periodEnd) +
        (key === ALL ? ' · Todas as campanhas' : ' · Campanha filtrada');
    }
  }

  function applyFilter(key) {
    const effectiveKey = normalizeKey(key);
    updateNavLinks(effectiveKey);

    const page = document.body.dataset.page;
    if (page === 'campaign-evolution.html') {
      updateCampaignEvolutionPage();
      return;
    }

    const detail = getDetail(effectiveKey);
    if (!detail) {
      return;
    }

    updateHeader(detail, effectiveKey);

    if (page === 'index.html') {
      updateIndexPage(detail, effectiveKey);
    } else if (page === 'food-banks.html') {
      updateFoodBanksPage(detail, effectiveKey);
    } else if (page === 'products.html') {
      updateProductsPage(detail, effectiveKey);
    } else if (page === 'payments.html') {
      updatePaymentsPage(detail, effectiveKey);
    } else if (page === 'timing.html') {
      updateTimingPage(detail);
    } else if (page === 'campaigns.html') {
      updateCampaignsPage(detail, effectiveKey);
    } else if (page === 'donors.html') {
      updateDonorsPage(detail, effectiveKey);
    } else if (page === 'subscriptions.html') {
      updateSubscriptionsPage(detail, effectiveKey);
    } else if (page === 'user-logins.html') {
      updateUserLoginsPage(detail, effectiveKey);
    } else if (page === 'subscription-list.html') {
      updateSubscriptionListPage(detail, effectiveKey);
    }
  }

  async function init() {
    try {
      payload = await loadPayload();
    } catch {
      return;
    }

    const campaignSelect = document.getElementById('campaignFilter');
    const periodoSelect = document.getElementById('periodoOficialFilter');
    const foodBankSelect = document.getElementById('foodBankFilter');
    if (!campaignSelect && !periodoSelect && !foodBankSelect) {
      return;
    }

    if (campaignSelect && Array.isArray(payload?.options) && payload.options.length > 0) {
      campaignSelect.innerHTML = '';
      payload.options.forEach((option) => {
        const element = document.createElement('option');
        element.value = option.key;
        element.textContent = option.label;
        campaignSelect.appendChild(element);
      });

      const key = getCampaignKey();
      const validKeys = payload.options.map((o) => o.key);
      campaignSelect.value = validKeys.includes(key) ? key : ALL;
      campaignSelect.addEventListener('change', () => {
        if (document.body.dataset.page === 'subscription-list.html') {
          const filters = getSubscriptionListFilters();
          const url = new URL(window.location.href);
          const effectiveKey = normalizeKey(campaignSelect.value);
          if (effectiveKey === ALL) {
            url.searchParams.delete('campaign');
          } else {
            url.searchParams.set('campaign', effectiveKey);
          }

          url.searchParams.delete('page');
          window.history.replaceState({}, '', url.pathname + url.search);
          applyFilter(campaignSelect.value);
          return;
        }

        setCampaignKey(campaignSelect.value);
      });
    }

    if (periodoSelect && Array.isArray(payload?.periodoOficialOptions) && payload.periodoOficialOptions.length > 0) {
      periodoSelect.innerHTML = '';
      payload.periodoOficialOptions.forEach((option) => {
        const element = document.createElement('option');
        element.value = option.key;
        element.textContent = option.label;
        periodoSelect.appendChild(element);
      });

      const periodoKey = getPeriodoOficialKey();
      const validPeriodoKeys = payload.periodoOficialOptions.map((o) => o.key);
      periodoSelect.value = validPeriodoKeys.includes(periodoKey) ? periodoKey : PERIODO_ALL;
      periodoSelect.addEventListener('change', () => setPeriodoOficialKey(periodoSelect.value));
    }

    if (foodBankSelect) {
      foodBankSelect.addEventListener('change', () => setFoodBankKey(foodBankSelect.value));
    }

    applyFilter(getCampaignKey());
  }

  document.addEventListener('DOMContentLoaded', init);
})();
