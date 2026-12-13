/* Button IMS - Live Dashboard async widget loader.
 *
 * Every KPI group, chart and table fetches from its own independent API endpoint
 * concurrently without blocking initial page render or any other widget. Navigating
 * away immediately aborts all in-flight requests so server/database work cancels too.
 */
(function () {
    'use strict';

    var root = document.getElementById('ims-dashboard');
    if (!root) {
        return;
    }

    var ims = window.ims = window.ims || {};
    var canViewCost = root.dataset.canViewCost === 'true';
    var charts = {};
    var pageAbortController = new AbortController();
    var activeRunController = null;
    var widgetTimeoutMs = 20000;

    function formatMoney(value) {
        if (typeof ims.formatMoney === 'function') {
            return ims.formatMoney(value);
        }
        var num = Number(value) || 0;
        return num.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatQty(value) {
        if (typeof ims.formatQty === 'function') {
            return ims.formatQty(value);
        }
        var num = Number(value) || 0;
        return num.toLocaleString('en-US', { minimumFractionDigits: 0, maximumFractionDigits: 4 });
    }

    function formatCompactMoney(value) {
        var num = Number(value) || 0;
        var abs = Math.abs(num);
        if (abs >= 1000000) {
            return (num / 1000000).toFixed(1).replace(/\.0$/, '') + 'M';
        }
        if (abs >= 1000) {
            return (num / 1000).toFixed(1).replace(/\.0$/, '') + 'k';
        }
        return num.toLocaleString('en-US', { maximumFractionDigits: 0 });
    }

    function escapeHtml(value) {
        if (value === null || value === undefined) {
            return '';
        }
        return String(value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function isDarkTheme() {
        return document.documentElement.getAttribute('data-bs-theme') === 'dark';
    }

    function themePalette() {
        var dark = isDarkTheme();
        return {
            textColor: dark ? '#dee2e6' : '#495057',
            mutedColor: dark ? '#adb5bd' : '#6c757d',
            gridColor: dark ? 'rgba(255, 255, 255, 0.09)' : 'rgba(0, 0, 0, 0.07)',
            borderColor: dark ? '#2b3035' : '#ffffff'
        };
    }

    function destroyChart(key) {
        if (charts[key]) {
            charts[key].destroy();
            delete charts[key];
        }
    }

    function setText(id, text) {
        var el = document.getElementById(id);
        if (el) {
            el.textContent = text;
        }
    }

    function setKpiLoading(valueId, subId) {
        var valEl = document.getElementById(valueId);
        if (valEl) {
            valEl.innerHTML = '<span class="ims-skeleton-line" aria-hidden="true"></span>';
        }
        var subEl = document.getElementById(subId);
        if (subEl) {
            subEl.innerHTML = '<span class="ims-skeleton-line ims-skeleton-line-sm" aria-hidden="true"></span>';
        }
    }

    function setKpiError(valueId, subId, retryFn) {
        var valEl = document.getElementById(valueId);
        if (valEl) {
            valEl.innerHTML = '<span class="text-body-secondary fs-6">Unavailable</span>';
        }
        var subEl = document.getElementById(subId);
        if (subEl) {
            subEl.innerHTML = '';
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'btn btn-link btn-sm p-0 text-danger text-decoration-none';
            btn.innerHTML = '<i class="bi bi-arrow-clockwise me-1"></i>Retry';
            btn.addEventListener('click', retryFn);
            subEl.appendChild(btn);
        }
    }

    function setChartState(wrapId, mode, message, retryFn) {
        var wrap = document.getElementById(wrapId);
        if (!wrap) {
            return;
        }
        var state = wrap.querySelector('[data-widget-state]');
        if (!state) {
            return;
        }

        if (mode === 'ready') {
            state.classList.add('d-none');
            return;
        }

        state.classList.remove('d-none');
        state.innerHTML = '';

        if (mode === 'loading') {
            state.innerHTML =
                '<span class="spinner-border spinner-border-sm text-primary" aria-hidden="true"></span>' +
                '<span class="small text-body-secondary">' + escapeHtml(message || 'Loading…') + '</span>';
            return;
        }

        if (mode === 'empty') {
            state.innerHTML =
                '<i class="bi bi-inbox fs-4 text-body-secondary" aria-hidden="true"></i>' +
                '<span class="small text-body-secondary">' + escapeHtml(message || 'No data for this period yet.') + '</span>';
            return;
        }

        if (mode === 'error') {
            var icon = document.createElement('i');
            icon.className = 'bi bi-exclamation-circle text-danger fs-5';
            var msg = document.createElement('span');
            msg.className = 'small text-body-secondary';
            msg.textContent = message || 'Could not load this widget.';
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'btn btn-sm btn-outline-danger py-0 px-2';
            btn.innerHTML = '<i class="bi bi-arrow-clockwise me-1"></i>Retry';
            if (typeof retryFn === 'function') {
                btn.addEventListener('click', retryFn);
            }
            state.appendChild(icon);
            state.appendChild(msg);
            state.appendChild(btn);
        }
    }

    /**
     * Performs an isolated async GET request with its own timeout and cancellation signal.
     */
    async function fetchJson(url, parentSignal) {
        if (!url) {
            throw new Error('Endpoint URL is missing.');
        }

        var localController = new AbortController();
        var timedOut = false;

        var onParentAbort = function () {
            localController.abort();
        };

        if (parentSignal) {
            if (parentSignal.aborted) {
                localController.abort();
            } else {
                parentSignal.addEventListener('abort', onParentAbort, { once: true });
            }
        }

        var timer = window.setTimeout(function () {
            timedOut = true;
            localController.abort();
        }, widgetTimeoutMs);

        try {
            var response = await window.fetch(url, {
                method: 'GET',
                credentials: 'same-origin',
                cache: 'no-store',
                signal: localController.signal,
                headers: {
                    'Accept': 'application/json',
                    'X-Requested-With': 'XMLHttpRequest'
                }
            });

            if (!response.ok) {
                throw new Error('HTTP ' + response.status);
            }

            return await response.json();
        } catch (err) {
            if (timedOut) {
                throw new Error('Request timed out.');
            }
            throw err;
        } finally {
            window.clearTimeout(timer);
            if (parentSignal) {
                parentSignal.removeEventListener('abort', onParentAbort);
            }
        }
    }

    function isAbortError(err, signal) {
        if (pageAbortController.signal.aborted || (signal && signal.aborted)) {
            return true;
        }
        return !!(err && err.name === 'AbortError');
    }

    // ---------------------------------------------------------------- 1. Sales KPIs
    async function loadSalesSummary(signal) {
        setKpiLoading('kpi-sales-month', 'kpi-sales-today');
        setKpiLoading('kpi-pending-so', 'kpi-pending-so-sub');

        try {
            var data = await fetchJson(root.dataset.salesSummaryUrl, signal);
            setText('kpi-sales-month', 'PKR ' + formatMoney(data.salesThisMonth));
            setText(
                'kpi-sales-today',
                'Today: PKR ' + formatMoney(data.salesToday) + ' (' + (data.invoicesTodayCount || 0) + ' inv)'
            );

            setText('kpi-pending-so', formatQty(data.pendingSalesOrdersCount));
            setText(
                'kpi-pending-so-sub',
                (data.invoicesThisMonthCount || 0) + ' invoice(s) billed this month'
            );
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            var retry = function () { loadSalesSummary(currentSignal()); };
            setKpiError('kpi-sales-month', 'kpi-sales-today', retry);
            setKpiError('kpi-pending-so', 'kpi-pending-so-sub', retry);
        }
    }

    // ---------------------------------------------------------------- 2. Purchase KPIs
    async function loadPurchaseSummary(signal) {
        setKpiLoading('kpi-purchase-month', 'kpi-purchase-today');
        setKpiLoading('kpi-pending-po', 'kpi-pending-po-sub');

        try {
            var data = await fetchJson(root.dataset.purchaseSummaryUrl, signal);
            setText('kpi-purchase-month', 'PKR ' + formatMoney(data.purchasesThisMonth));
            setText(
                'kpi-purchase-today',
                'Today: PKR ' + formatMoney(data.purchasesToday) + ' (' + (data.grnsTodayCount || 0) + ' GRN)'
            );

            setText('kpi-pending-po', formatQty(data.pendingPurchaseOrdersCount));
            setText(
                'kpi-pending-po-sub',
                (data.grnsThisMonthCount || 0) + ' receipt(s) posted this month'
            );
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            var retry = function () { loadPurchaseSummary(currentSignal()); };
            setKpiError('kpi-purchase-month', 'kpi-purchase-today', retry);
            setKpiError('kpi-pending-po', 'kpi-pending-po-sub', retry);
        }
    }

    // ---------------------------------------------------------------- 3. Inventory KPIs
    async function loadInventorySummary(signal) {
        if (canViewCost) {
            setKpiLoading('kpi-stock-value', 'kpi-stock-items');
        }
        setKpiLoading('kpi-low-stock', 'kpi-low-stock-sub');

        try {
            var data = await fetchJson(root.dataset.inventorySummaryUrl, signal);

            if (canViewCost && data.canViewCost && data.stockValue !== null && data.stockValue !== undefined) {
                setText('kpi-stock-value', 'PKR ' + formatMoney(data.stockValue));
                setText('kpi-stock-items', formatQty(data.stockedItemsCount) + ' item(s) currently in stock');
            }

            var lowCount = Number(data.lowStockCount) || 0;
            var lowEl = document.getElementById('kpi-low-stock');
            if (lowEl) {
                lowEl.textContent = formatQty(lowCount);
                lowEl.classList.toggle('text-danger', lowCount > 0);
            }
            setText(
                'kpi-low-stock-sub',
                lowCount > 0 ? 'At or below reorder threshold' : 'All active items above reorder level'
            );
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            var retry = function () { loadInventorySummary(currentSignal()); };
            if (canViewCost) {
                setKpiError('kpi-stock-value', 'kpi-stock-items', retry);
            }
            setKpiError('kpi-low-stock', 'kpi-low-stock-sub', retry);
        }
    }

    // ---------------------------------------------------------------- 4. Finance KPIs
    async function loadFinanceSummary(signal) {
        setKpiLoading('kpi-receivable', 'kpi-receivable-sub');
        setKpiLoading('kpi-payable', 'kpi-payable-sub');

        try {
            var data = await fetchJson(root.dataset.financeSummaryUrl, signal);

            setText('kpi-receivable', 'PKR ' + formatMoney(data.totalReceivable));
            setText('kpi-receivable-sub', (data.openInvoicesCount || 0) + ' open invoice(s) + opening');

            setText('kpi-payable', 'PKR ' + formatMoney(data.totalPayable));
            setText('kpi-payable-sub', (data.openPayablesCount || 0) + ' open PO/GRN payable(s) + opening');
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            var retry = function () { loadFinanceSummary(currentSignal()); };
            setKpiError('kpi-receivable', 'kpi-receivable-sub', retry);
            setKpiError('kpi-payable', 'kpi-payable-sub', retry);
        }
    }

    // ---------------------------------------------------------------- 5. Monthly Sales vs Purchase Chart
    async function loadSalesVsPurchase(signal) {
        setChartState('wrap-sales-vs-purchase', 'loading', 'Loading monthly trade data…');

        try {
            var rows = await fetchJson(root.dataset.salesVsPurchaseUrl, signal);
            destroyChart('salesVsPurchase');

            if (!Array.isArray(rows) || rows.length === 0 ||
                !rows.some(function (r) { return (Number(r.sales) || 0) > 0 || (Number(r.purchases) || 0) > 0; })) {
                setChartState('wrap-sales-vs-purchase', 'empty', 'No posted invoices or goods receipts in the last 12 months.');
                return;
            }

            if (!window.Chart) {
                setChartState('wrap-sales-vs-purchase', 'error', 'Chart library is unavailable.');
                return;
            }

            setChartState('wrap-sales-vs-purchase', 'ready');
            var palette = themePalette();
            var canvas = document.getElementById('chart-sales-vs-purchase');

            charts.salesVsPurchase = new window.Chart(canvas, {
                type: 'bar',
                data: {
                    labels: rows.map(function (r) { return r.label; }),
                    datasets: [
                        {
                            label: 'Sales (Invoices)',
                            data: rows.map(function (r) { return Number(r.sales) || 0; }),
                            backgroundColor: 'rgba(13, 110, 253, 0.78)',
                            borderColor: '#0d6efd',
                            borderWidth: 1,
                            borderRadius: 4
                        },
                        {
                            label: 'Purchases (GRNs)',
                            data: rows.map(function (r) { return Number(r.purchases) || 0; }),
                            backgroundColor: 'rgba(25, 135, 84, 0.78)',
                            borderColor: '#198754',
                            borderWidth: 1,
                            borderRadius: 4
                        }
                    ]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    interaction: { mode: 'index', intersect: false },
                    plugins: {
                        legend: {
                            labels: { color: palette.textColor }
                        },
                        tooltip: {
                            callbacks: {
                                label: function (ctx) {
                                    return ctx.dataset.label + ': PKR ' + formatMoney(ctx.parsed.y);
                                }
                            }
                        }
                    },
                    scales: {
                        x: {
                            ticks: { color: palette.mutedColor },
                            grid: { display: false }
                        },
                        y: {
                            beginAtZero: true,
                            ticks: {
                                color: palette.mutedColor,
                                callback: function (val) { return formatCompactMoney(val); }
                            },
                            grid: { color: palette.gridColor }
                        }
                    }
                }
            });
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            setChartState('wrap-sales-vs-purchase', 'error', 'Failed to load monthly sales vs. purchases.', function () {
                loadSalesVsPurchase(currentSignal());
            });
        }
    }

    // ---------------------------------------------------------------- 6. Stock Value by Category Chart
    async function loadStockByCategory(signal) {
        if (!canViewCost || !root.dataset.stockByCategoryUrl) {
            return;
        }

        setChartState('wrap-stock-by-category', 'loading', 'Loading category valuation…');

        try {
            var rows = await fetchJson(root.dataset.stockByCategoryUrl, signal);
            destroyChart('stockByCategory');

            if (!Array.isArray(rows) || rows.length === 0) {
                setChartState('wrap-stock-by-category', 'empty', 'No positive stock valuation found.');
                return;
            }

            if (!window.Chart) {
                setChartState('wrap-stock-by-category', 'error', 'Chart library is unavailable.');
                return;
            }

            setChartState('wrap-stock-by-category', 'ready');
            var palette = themePalette();
            var colors = [
                '#0d6efd', '#198754', '#fd7e14', '#6f42c1', '#20c997',
                '#dc3545', '#0dcaf0', '#ffc107', '#6610f2', '#adb5bd'
            ];
            var canvas = document.getElementById('chart-stock-by-category');

            charts.stockByCategory = new window.Chart(canvas, {
                type: 'doughnut',
                data: {
                    labels: rows.map(function (r) { return r.category; }),
                    datasets: [
                        {
                            data: rows.map(function (r) { return Number(r.value) || 0; }),
                            backgroundColor: rows.map(function (_, i) { return colors[i % colors.length]; }),
                            borderColor: palette.borderColor,
                            borderWidth: 2
                        }
                    ]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    cutout: '58%',
                    plugins: {
                        legend: {
                            position: 'bottom',
                            labels: {
                                color: palette.textColor,
                                boxWidth: 12,
                                padding: 12
                            }
                        },
                        tooltip: {
                            callbacks: {
                                label: function (ctx) {
                                    var item = rows[ctx.dataIndex];
                                    var countText = item ? ' (' + item.itemCount + ' items)' : '';
                                    return ctx.label + ': PKR ' + formatMoney(ctx.parsed) + countText;
                                }
                            }
                        }
                    }
                }
            });
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            setChartState('wrap-stock-by-category', 'error', 'Failed to load stock valuation by category.', function () {
                loadStockByCategory(currentSignal());
            });
        }
    }

    // ---------------------------------------------------------------- 7. Production Output & Scrap % Chart
    async function loadProductionOutput(signal) {
        setChartState('wrap-production-output', 'loading', 'Loading production output…');

        try {
            var data = await fetchJson(root.dataset.productionOutputUrl, signal);
            destroyChart('productionOutput');

            var activeBadge = document.getElementById('badge-prod-active');
            if (activeBadge) {
                var activeCount = Number(data && data.activeOrdersCount) || 0;
                activeBadge.textContent = activeCount + ' active on floor';
                activeBadge.classList.remove('d-none');
            }

            var rows = (data && Array.isArray(data.points)) ? data.points : [];
            if (rows.length === 0 ||
                !rows.some(function (r) { return (Number(r.goodQty) || 0) > 0 || (Number(r.scrapQty) || 0) > 0; })) {
                setChartState('wrap-production-output', 'empty', 'No completed production orders in the last 12 months.');
                return;
            }

            if (!window.Chart) {
                setChartState('wrap-production-output', 'error', 'Chart library is unavailable.');
                return;
            }

            setChartState('wrap-production-output', 'ready');
            var palette = themePalette();
            var canvas = document.getElementById('chart-production-output');

            charts.productionOutput = new window.Chart(canvas, {
                type: 'line',
                data: {
                    labels: rows.map(function (r) { return r.label; }),
                    datasets: [
                        {
                            label: 'Good Output (Base Qty)',
                            data: rows.map(function (r) { return Number(r.goodQty) || 0; }),
                            yAxisID: 'yQty',
                            borderColor: '#198754',
                            backgroundColor: 'rgba(25, 135, 84, 0.16)',
                            fill: true,
                            tension: 0.3,
                            pointRadius: 3
                        },
                        {
                            label: 'Scrap %',
                            data: rows.map(function (r) { return Number(r.scrapPercent) || 0; }),
                            yAxisID: 'yScrap',
                            borderColor: '#dc3545',
                            backgroundColor: '#dc3545',
                            borderDash: [5, 4],
                            fill: false,
                            tension: 0.25,
                            pointRadius: 3
                        }
                    ]
                },
                options: {
                    responsive: true,
                    maintainAspectRatio: false,
                    interaction: { mode: 'index', intersect: false },
                    plugins: {
                        legend: {
                            labels: { color: palette.textColor }
                        },
                        tooltip: {
                            callbacks: {
                                label: function (ctx) {
                                    if (ctx.dataset.yAxisID === 'yScrap') {
                                        var pt = rows[ctx.dataIndex];
                                        var scrapQtyText = pt ? ' (' + formatQty(pt.scrapQty) + ' scrap)' : '';
                                        return 'Scrap: ' + formatMoney(ctx.parsed.y) + '%' + scrapQtyText;
                                    }
                                    return 'Good Output: ' + formatQty(ctx.parsed.y);
                                }
                            }
                        }
                    },
                    scales: {
                        x: {
                            ticks: { color: palette.mutedColor },
                            grid: { display: false }
                        },
                        yQty: {
                            type: 'linear',
                            position: 'left',
                            beginAtZero: true,
                            ticks: {
                                color: palette.mutedColor,
                                callback: function (val) { return formatCompactMoney(val); }
                            },
                            grid: { color: palette.gridColor }
                        },
                        yScrap: {
                            type: 'linear',
                            position: 'right',
                            beginAtZero: true,
                            suggestedMax: 15,
                            ticks: {
                                color: palette.mutedColor,
                                callback: function (val) { return val + '%'; }
                            },
                            grid: { drawOnChartArea: false }
                        }
                    }
                }
            });
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            setChartState('wrap-production-output', 'error', 'Failed to load production trend.', function () {
                loadProductionOutput(currentSignal());
            });
        }
    }

    // ---------------------------------------------------------------- 8. Top 10 Selling Items Chart
    async function loadTopItems(signal) {
        setChartState('wrap-top-items', 'loading', 'Loading top selling items…');

        try {
            var rows = await fetchJson(root.dataset.topItemsUrl, signal);
            destroyChart('topItems');

            if (!Array.isArray(rows) || rows.length === 0) {
                setChartState('wrap-top-items', 'empty', 'No invoiced items in the last 12 months.');
                return;
            }

            if (!window.Chart) {
                setChartState('wrap-top-items', 'error', 'Chart library is unavailable.');
                return;
            }

            setChartState('wrap-top-items', 'ready');
            var palette = themePalette();
            var canvas = document.getElementById('chart-top-items');

            charts.topItems = new window.Chart(canvas, {
                type: 'bar',
                data: {
                    labels: rows.map(function (r) {
                        var title = r.code ? (r.code + ' · ' + r.name) : r.name;
                        return title.length > 30 ? title.slice(0, 28) + '…' : title;
                    }),
                    datasets: [
                        {
                            label: 'Sold Qty (Base)',
                            data: rows.map(function (r) { return Number(r.qtySoldBase) || 0; }),
                            backgroundColor: 'rgba(13, 110, 253, 0.78)',
                            borderColor: '#0d6efd',
                            borderWidth: 1,
                            borderRadius: 4
                        }
                    ]
                },
                options: {
                    indexAxis: 'y',
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: {
                        legend: { display: false },
                        tooltip: {
                            callbacks: {
                                title: function (items) {
                                    var row = items.length ? rows[items[0].dataIndex] : null;
                                    return row ? (row.code + ' — ' + row.name) : '';
                                },
                                label: function (ctx) {
                                    var row = rows[ctx.dataIndex];
                                    var uom = (row && row.baseUom) ? (' ' + row.baseUom) : '';
                                    var amt = row ? (' · PKR ' + formatMoney(row.salesAmount)) : '';
                                    return 'Qty: ' + formatQty(ctx.parsed.x) + uom + amt;
                                }
                            }
                        }
                    },
                    scales: {
                        x: {
                            beginAtZero: true,
                            ticks: {
                                color: palette.mutedColor,
                                callback: function (val) { return formatCompactMoney(val); }
                            },
                            grid: { color: palette.gridColor }
                        },
                        y: {
                            ticks: { color: palette.textColor },
                            grid: { display: false }
                        }
                    }
                }
            });
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            setChartState('wrap-top-items', 'error', 'Failed to load top selling items.', function () {
                loadTopItems(currentSignal());
            });
        }
    }

    // ---------------------------------------------------------------- 9. Top 5 Customers Chart
    async function loadTopCustomers(signal) {
        setChartState('wrap-top-customers', 'loading', 'Loading top customers…');

        try {
            var rows = await fetchJson(root.dataset.topCustomersUrl, signal);
            destroyChart('topCustomers');

            if (!Array.isArray(rows) || rows.length === 0) {
                setChartState('wrap-top-customers', 'empty', 'No customer invoices in the last 12 months.');
                return;
            }

            if (!window.Chart) {
                setChartState('wrap-top-customers', 'error', 'Chart library is unavailable.');
                return;
            }

            setChartState('wrap-top-customers', 'ready');
            var palette = themePalette();
            var canvas = document.getElementById('chart-top-customers');

            charts.topCustomers = new window.Chart(canvas, {
                type: 'bar',
                data: {
                    labels: rows.map(function (r) {
                        return r.name && r.name.length > 26 ? r.name.slice(0, 24) + '…' : r.name;
                    }),
                    datasets: [
                        {
                            label: 'Billed Sales (PKR)',
                            data: rows.map(function (r) { return Number(r.totalSales) || 0; }),
                            backgroundColor: 'rgba(13, 202, 240, 0.72)',
                            borderColor: '#0dcaf0',
                            borderWidth: 1,
                            borderRadius: 4
                        }
                    ]
                },
                options: {
                    indexAxis: 'y',
                    responsive: true,
                    maintainAspectRatio: false,
                    plugins: {
                        legend: { display: false },
                        tooltip: {
                            callbacks: {
                                title: function (items) {
                                    var row = items.length ? rows[items[0].dataIndex] : null;
                                    return row ? (row.code + ' — ' + row.name) : '';
                                },
                                label: function (ctx) {
                                    var row = rows[ctx.dataIndex];
                                    var countText = row ? (' (' + row.invoiceCount + ' inv)') : '';
                                    return 'PKR ' + formatMoney(ctx.parsed.x) + countText;
                                }
                            }
                        }
                    },
                    scales: {
                        x: {
                            beginAtZero: true,
                            ticks: {
                                color: palette.mutedColor,
                                callback: function (val) { return formatCompactMoney(val); }
                            },
                            grid: { color: palette.gridColor }
                        },
                        y: {
                            ticks: { color: palette.textColor },
                            grid: { display: false }
                        }
                    }
                }
            });
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            setChartState('wrap-top-customers', 'error', 'Failed to load top customers.', function () {
                loadTopCustomers(currentSignal());
            });
        }
    }

    // ---------------------------------------------------------------- 10. Low Stock Table
    async function loadLowStock(signal) {
        var stateEl = document.getElementById('low-stock-state');
        var tableWrap = document.getElementById('low-stock-table-wrap');
        var tbody = document.getElementById('low-stock-tbody');

        if (!stateEl || !tableWrap || !tbody) {
            return;
        }

        tableWrap.classList.add('d-none');
        stateEl.classList.remove('d-none');
        stateEl.innerHTML =
            '<span class="spinner-border spinner-border-sm text-primary me-2" aria-hidden="true"></span>' +
            '<span class="small text-body-secondary">Checking stock reorder levels…</span>';

        try {
            var rows = await fetchJson(root.dataset.lowStockUrl, signal);

            if (!Array.isArray(rows) || rows.length === 0) {
                stateEl.innerHTML =
                    '<i class="bi bi-check-circle text-success fs-4 d-block mb-1" aria-hidden="true"></i>' +
                    '<span class="small text-body-secondary">All active items are above their reorder levels.</span>';
                return;
            }

            tbody.innerHTML = rows.map(function (r) {
                var uom = r.baseUom ? (' <span class="text-body-secondary small">' + escapeHtml(r.baseUom) + '</span>') : '';
                var qtyClass = (Number(r.qtyOnHand) || 0) <= 0 ? 'text-danger fw-bold' : 'text-warning-emphasis fw-semibold';
                return '<tr>' +
                    '<td class="ps-3">' +
                        '<div class="fw-semibold">' + escapeHtml(r.code) + '</div>' +
                        '<div class="small text-body-secondary text-truncate" style="max-width: 240px;">' + escapeHtml(r.name) + '</div>' +
                    '</td>' +
                    '<td class="small">' + escapeHtml(r.category || '—') + '</td>' +
                    '<td class="text-end ' + qtyClass + '">' + escapeHtml(formatQty(r.qtyOnHand)) + uom + '</td>' +
                    '<td class="text-end">' + escapeHtml(formatQty(r.reorderLevel)) + uom + '</td>' +
                    '<td class="text-end pe-3">' + escapeHtml(formatQty(r.reorderQty)) + uom + '</td>' +
                    '</tr>';
            }).join('');

            stateEl.classList.add('d-none');
            tableWrap.classList.remove('d-none');
        } catch (err) {
            if (isAbortError(err, signal)) {
                return;
            }
            stateEl.innerHTML = '';
            var msg = document.createElement('div');
            msg.className = 'small text-body-secondary mb-2';
            msg.textContent = 'Could not load low-stock items.';
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'btn btn-sm btn-outline-danger py-0 px-2';
            btn.innerHTML = '<i class="bi bi-arrow-clockwise me-1"></i>Retry';
            btn.addEventListener('click', function () { loadLowStock(currentSignal()); });
            stateEl.appendChild(msg);
            stateEl.appendChild(btn);
        }
    }

    function currentSignal() {
        return activeRunController ? activeRunController.signal : pageAbortController.signal;
    }

    /**
     * Launches all 10 independent widget loaders concurrently without waiting for one before starting
     * the next. Each widget settles and renders on its own timeline.
     */
    function loadAllWidgets() {
        if (activeRunController) {
            activeRunController.abort();
        }

        activeRunController = new AbortController();
        var runSignal = activeRunController.signal;

        var abortFromPage = function () {
            if (activeRunController) {
                activeRunController.abort();
            }
        };
        pageAbortController.signal.addEventListener('abort', abortFromPage, { once: true });

        var updatedEl = document.getElementById('ims-dashboard-updated');
        var refreshBtn = document.getElementById('ims-dashboard-refresh');
        if (updatedEl) {
            updatedEl.textContent = 'Refreshing widgets…';
        }
        if (refreshBtn) {
            refreshBtn.disabled = true;
        }

        // Fire all endpoints independently in parallel (Promise.allSettled never rejects or short-circuits).
        var tasks = [
            loadSalesSummary(runSignal),
            loadPurchaseSummary(runSignal),
            loadInventorySummary(runSignal),
            loadFinanceSummary(runSignal),
            loadSalesVsPurchase(runSignal),
            loadProductionOutput(runSignal),
            loadTopItems(runSignal),
            loadTopCustomers(runSignal),
            loadLowStock(runSignal)
        ];

        if (canViewCost && root.dataset.stockByCategoryUrl) {
            tasks.push(loadStockByCategory(runSignal));
        }

        Promise.allSettled(tasks).then(function () {
            pageAbortController.signal.removeEventListener('abort', abortFromPage);
            if (runSignal.aborted) {
                return;
            }
            if (refreshBtn) {
                refreshBtn.disabled = false;
            }
            if (updatedEl) {
                var now = new Date();
                updatedEl.textContent = 'Updated at ' + now.toLocaleTimeString('en-GB', {
                    hour: '2-digit',
                    minute: '2-digit',
                    second: '2-digit'
                });
            }
        });
    }

    // Re-tint existing Chart.js instances on dark/light theme toggle without re-querying the server.
    function syncChartThemes() {
        var palette = themePalette();
        Object.keys(charts).forEach(function (key) {
            var chart = charts[key];
            if (!chart) {
                return;
            }

            if (chart.options.plugins && chart.options.plugins.legend && chart.options.plugins.legend.labels) {
                chart.options.plugins.legend.labels.color = palette.textColor;
            }

            if (key === 'stockByCategory' && chart.data.datasets[0]) {
                chart.data.datasets[0].borderColor = palette.borderColor;
            }

            if (chart.options.scales) {
                Object.keys(chart.options.scales).forEach(function (axisKey) {
                    var axis = chart.options.scales[axisKey];
                    if (axis.ticks) {
                        axis.ticks.color = (axisKey === 'y' && (key === 'topItems' || key === 'topCustomers'))
                            ? palette.textColor
                            : palette.mutedColor;
                    }
                    if (axis.grid && axis.grid.display !== false && axis.grid.drawOnChartArea !== false) {
                        axis.grid.color = palette.gridColor;
                    }
                });
            }

            chart.update('none');
        });
    }

    var refreshButton = document.getElementById('ims-dashboard-refresh');
    if (refreshButton) {
        refreshButton.addEventListener('click', loadAllWidgets);
    }

    // Cancel any in-flight widget queries immediately when leaving the dashboard page.
    window.addEventListener('pagehide', function () {
        pageAbortController.abort();
    });
    window.addEventListener('beforeunload', function () {
        pageAbortController.abort();
    });

    if (window.MutationObserver) {
        var observer = new MutationObserver(function (mutations) {
            for (var i = 0; i < mutations.length; i++) {
                if (mutations[i].attributeName === 'data-bs-theme') {
                    syncChartThemes();
                    break;
                }
            }
        });
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-bs-theme'] });
    }

    // Defer starting fetches by one animation frame so the browser paints the page shell immediately.
    if (typeof window.requestAnimationFrame === 'function') {
        window.requestAnimationFrame(function () {
            loadAllWidgets();
        });
    } else {
        window.setTimeout(loadAllWidgets, 0);
    }
})();
