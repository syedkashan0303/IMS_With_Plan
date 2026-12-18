/* Button IMS - client helpers. */
(function () {
    'use strict';

    var ims = window.ims = window.ims || {};

    ims.antiForgeryToken = function () {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    };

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

    function badge(text, variant, icon) {
        var content = icon
            ? '<i class="bi ' + icon + ' me-1"></i>' + escapeHtml(text)
            : escapeHtml(text);
        return '<span class="badge text-bg-' + variant + '">' + content + '</span>';
    }

    function formatDateTime(value) {
        if (!value) {
            return '<span class="text-body-secondary">Never</span>';
        }

        var date = new Date(value);
        if (isNaN(date.getTime())) {
            return escapeHtml(value);
        }

        return '<span title="' + escapeHtml(date.toISOString()) + '">' +
            escapeHtml(date.toLocaleString('en-GB', {
                day: '2-digit',
                month: 'short',
                year: 'numeric',
                hour: '2-digit',
                minute: '2-digit',
                hour12: false
            })) +
            '</span>';
    }

    function urls() {
        var element = document.getElementById('ims-urls');
        return element ? element.dataset : {};
    }

    // A grid action column only exists when the server rendered its edit URL,
    // which it does for users who hold the matching manage permission.
    function actionUrlKey(data) {
        switch (data) {
            case 'itemActions': return 'itemEditUrl';
            case 'uomActions': return 'uomEditUrl';
            case 'categoryActions': return 'categoryEditUrl';
            case 'warehouseActions': return 'warehouseEditUrl';
            case 'supplierActions': return 'supplierEditUrl';
            case 'customerActions': return 'customerEditUrl';
            case 'stockOnHandActions': return 'stockLedgerUrl';
            case 'adjustmentActions': return 'adjustmentDetailsUrl';
            case 'transferActions': return 'transferDetailsUrl';
            case 'poActions': return 'poDetailsUrl';
            case 'soActions': return 'soDetailsUrl';
            case 'delActions': return 'delDetailsUrl';
            case 'invActions': return 'invDetailsUrl';
            case 'custPayActions': return 'custPayDetailsUrl';
            case 'payActions': return 'paymentDetailsUrl';
            default: return null;
        }
    }

    function formatQty(value) {
        if (value === null || value === undefined || value === '') {
            return '<span class="text-body-secondary">&mdash;</span>';
        }

        var number = Number(value);
        if (isNaN(number)) {
            return escapeHtml(value);
        }

        return escapeHtml(number.toLocaleString('en-US', {
            minimumFractionDigits: 0,
            maximumFractionDigits: 4
        }));
    }

    function formatMoney(value) {
        if (value === null || value === undefined || value === '') {
            return '<span class="text-body-secondary">&mdash;</span>';
        }

        var number = Number(value);
        if (isNaN(number)) {
            return escapeHtml(value);
        }

        return escapeHtml(number.toLocaleString('en-US', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        }));
    }

    function formatCost(value) {
        if (value === null || value === undefined || value === '') {
            return '<span class="text-body-secondary">&mdash;</span>';
        }

        var number = Number(value);
        if (isNaN(number)) {
            return escapeHtml(value);
        }

        return escapeHtml(number.toLocaleString('en-US', {
            minimumFractionDigits: 0,
            maximumFractionDigits: 4
        }));
    }

    function formatDate(value) {
        if (!value) {
            return '';
        }

        var date = new Date(value);
        if (isNaN(date.getTime())) {
            return escapeHtml(value);
        }

        return escapeHtml(date.toLocaleDateString('en-GB', {
            day: '2-digit',
            month: 'short',
            year: 'numeric'
        }));
    }

    function signedQty(value) {
        if (value === null || value === undefined || value === '') {
            return '';
        }

        var number = Number(value);
        if (isNaN(number)) {
            return escapeHtml(value);
        }

        var text = (number > 0 ? '+' : '') + number.toLocaleString('en-US', {
            minimumFractionDigits: 0,
            maximumFractionDigits: 4
        });

        return '<span class="' + (number > 0 ? 'text-success' : number < 0 ? 'text-danger' : 'text-body-secondary') +
            '">' + escapeHtml(text) + '</span>';
    }

    function postForm(action, fields, confirmText, buttonHtml) {
        var html = '<form method="post" action="' + escapeHtml(action) + '" class="d-inline"' +
            (confirmText ? ' data-confirm="' + escapeHtml(confirmText) + '"' : '') + '>' +
            '<input type="hidden" name="__RequestVerificationToken" value="' + escapeHtml(ims.antiForgeryToken()) + '" />';

        Object.keys(fields).forEach(function (key) {
            html += '<input type="hidden" name="' + escapeHtml(key) + '" value="' + escapeHtml(fields[key]) + '" />';
        });

        return html + buttonHtml + '</form>';
    }

    var renderers = {
        fullName: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        userName: function (data) {
            return escapeHtml(data);
        },
        email: function (data) {
            return data ? '<a href="mailto:' + escapeHtml(data) + '">' + escapeHtml(data) + '</a>' : '';
        },
        roles: function (data) {
            if (!data) {
                return '<span class="text-body-secondary">No roles</span>';
            }

            return String(data).split(',').map(function (role) {
                return badge(role.trim(), 'secondary');
            }).join(' ');
        },
        isActive: function (data, type, row) {
            var html = data ? badge('Active', 'success') : badge('Inactive', 'secondary');
            if (row && row.isLockedOut) {
                html += ' ' + badge('Locked', 'warning', 'bi-lock');
            }
            return html;
        },
        date: formatDate,
        orderDate: formatDate,
        poNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        total: formatMoney,
        subTotal: formatMoney,
        taxTotal: formatMoney,
        amount: formatMoney,
        grnCount: formatQty,
        invoiceCount: formatQty,
        dueDate: formatDate,
        paidAmount: formatMoney,
        totalAmount: formatMoney,
        remainingAmount: formatMoney,
        installmentCount: formatQty,
        outstanding: formatMoney,
        qtyOnHand: formatQty,
        outputQtyBase: formatQty,
        plannedQtyBase: formatQty,
        goodQtyBase: formatQty,
        totalQty: formatQty,
        reorderLevel: formatQty,
        reorderQty: formatQty,
        systemQty: formatQty,
        countedQty: formatQty,
        diffQty: signedQty,
        avgCost: formatCost,
        unitCost: formatCost,
        value: formatMoney,
        totalValue: formatMoney,
        runningBalance: formatQty,
        qtyBase: signedQty,
        status: function (data) {
            var variants = {
                Draft: 'warning',
                Approved: 'primary',
                PartiallyReceived: 'warning',
                'Partially received': 'warning',
                Received: 'success',
                Posted: 'success',
                Closed: 'dark',
                Cancelled: 'danger',
                Confirmed: 'primary',
                PartiallyDelivered: 'warning',
                'Partially delivered': 'warning',
                Delivered: 'success',
                Invoiced: 'info',
                Paid: 'success',
                Unpaid: 'warning',
                Partial: 'warning',
                'Partially paid': 'info',
                PartiallyPaid: 'info',
                Pending: 'warning',
                Planned: 'secondary',
                Released: 'primary',
                InProgress: 'warning',
                'In progress': 'warning',
                Completed: 'success'
            };

            return badge(data, variants[data] || 'secondary');
        },
        statusName: function (data) {
            return renderers.status(data);
        },
        bomCode: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        bomActions: function (data, type, row) {
            var u = urls();
            if (!u.bomDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View BOM" href="' +
                escapeHtml(u.bomDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        prodNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        prodActions: function (data, type, row) {
            var u = urls();
            if (!u.prodDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View production order" href="' +
                escapeHtml(u.prodDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        grnNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        grnActions: function (data, type, row) {
            var u = urls();
            if (!u.grnDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View goods receipt" href="' +
                escapeHtml(u.grnDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        payNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        isCancelled: function (data) {
            return data ? badge('Cancelled', 'danger') : badge('Posted', 'success');
        },
        payActions: function (data, type, row) {
            var u = urls();
            if (!u.paymentDetailsUrl) {
                return '';
            }

            var canPay = row && row.remainingAmount > 0 && row.statusName !== 'Cancelled';
            var label = canPay ? 'Pay / View' : 'View';
            var cls = canPay ? 'btn btn-sm btn-outline-primary' : 'btn btn-sm btn-outline-secondary';

            return '<a class="' + cls + '" title="View PO payment & history" href="' +
                escapeHtml(u.paymentDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye me-1"></i>' + label + '</a>';
        },
        soNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        soActions: function (data, type, row) {
            var u = urls();
            if (!u.soDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View sales order" href="' +
                escapeHtml(u.soDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        deliveryNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        delActions: function (data, type, row) {
            var u = urls();
            if (!u.delDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View delivery" href="' +
                escapeHtml(u.delDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        invoiceNo: function (data) {
            return '<span class="fw-semibold">' + escapeHtml(data) + '</span>';
        },
        invoiceStatus: function (data) {
            var variants = {
                Unpaid: 'warning',
                'Partially paid': 'warning',
                Paid: 'success',
                Cancelled: 'danger'
            };

            return badge(data, variants[data] || 'secondary');
        },
        statusName: function (data) {
            return renderers.status(data);
        },
        invActions: function (data, type, row) {
            var u = urls();
            if (!u.invDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View invoice" href="' +
                escapeHtml(u.invDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        custPayActions: function (data, type, row) {
            var u = urls();
            if (!u.custPayDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View customer payment" href="' +
                escapeHtml(u.custPayDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        poActions: function (data, type, row) {
            var u = urls();
            if (!u.poDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View purchase order" href="' +
                escapeHtml(u.poDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        stockOnHandActions: function (data, type, row) {
            var u = urls();
            var buttons = [];

            if (u.transferCreateUrl) {
                buttons.push(
                    '<a class="btn btn-sm btn-outline-primary" title="Transfer stock to another warehouse" href="' +
                    escapeHtml(u.transferCreateUrl) + '?itemId=' + encodeURIComponent(row.itemId) +
                    '&fromWarehouseId=' + encodeURIComponent(row.warehouseId || '') + '">' +
                    '<i class="bi bi-arrow-left-right"></i></a>'
                );
            }

            if (u.stockLedgerUrl) {
                buttons.push(
                    '<a class="btn btn-sm btn-outline-secondary" title="View stock ledger" href="' +
                    escapeHtml(u.stockLedgerUrl) + '?itemId=' + encodeURIComponent(row.itemId) +
                    '&warehouseId=' + encodeURIComponent(row.warehouseId || '') + '">' +
                    '<i class="bi bi-journal-text"></i></a>'
                );
            }

            return buttons.length > 0 ? '<div class="d-inline-flex gap-1">' + buttons.join('') + '</div>' : '';
        },
        adjustmentActions: function (data, type, row) {
            var u = urls();
            if (!u.adjustmentDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View adjustment" href="' +
                escapeHtml(u.adjustmentDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        transferActions: function (data, type, row) {
            var u = urls();
            if (!u.transferDetailsUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-secondary" title="View transfer" href="' +
                escapeHtml(u.transferDetailsUrl) + '/' + row.id + '"><i class="bi bi-eye"></i></a>';
        },
        isSystemRole: function (data) {
            return data ? badge('System', 'info') : badge('Custom', 'secondary');
        },
        succeeded: function (data, type, row) {
            if (data) {
                return badge('Success', 'success');
            }

            var html = badge('Failed', 'danger');
            if (row && row.failureReason) {
                html += '<div class="small text-body-secondary">' + escapeHtml(row.failureReason) + '</div>';
            }
            return html;
        },
        action: function (data) {
            var variant = data === 'Added' ? 'success' : data === 'Modified' ? 'warning' : 'danger';
            return badge(data, variant);
        },
        userAgent: function (data) {
            if (!data) {
                return '';
            }
            return '<span class="ims-user-agent" title="' + escapeHtml(data) + '">' + escapeHtml(data) + '</span>';
        },
        lastLoginAtUtc: formatDateTime,
        createdAtUtc: formatDateTime,
        timestampUtc: formatDateTime,
        userActions: function (data, type, row) {
            var u = urls();
            var name = row.fullName || row.userName;
            var html = '';

            html += '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.userEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a> ';
            html += '<a class="btn btn-sm btn-outline-secondary" href="' + escapeHtml(u.userResetUrl) + '/' + row.id +
                '" title="Reset password"><i class="bi bi-key"></i></a> ';

            if (row.isActive) {
                html += postForm(u.userSetActiveUrl, { id: row.id, isActive: 'false' },
                    'Deactivate "' + name + '"? The user will no longer be able to sign in.',
                    '<button type="submit" class="btn btn-sm btn-outline-warning" title="Deactivate"><i class="bi bi-pause-circle"></i></button>');
            } else {
                html += postForm(u.userSetActiveUrl, { id: row.id, isActive: 'true' }, null,
                    '<button type="submit" class="btn btn-sm btn-outline-success" title="Activate"><i class="bi bi-play-circle"></i></button>');
            }

            return html;
        },
        itemActions: function (data, type, row) {
            var u = urls();
            if (!u.itemEditUrl) {
                return '';
            }

            return '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.itemEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a>';
        },
        uomActions: function (data, type, row) {
            var u = urls();
            if (!u.uomEditUrl) {
                return '';
            }

            var html = '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.uomEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a> ';
            html += postForm(u.uomDeleteUrl, { id: row.id },
                'Delete unit "' + (row.name || '') + '"? Items that use it keep their conversions.',
                '<button type="submit" class="btn btn-sm btn-outline-danger" title="Delete"><i class="bi bi-trash"></i></button>');
            return html;
        },
        categoryActions: function (data, type, row) {
            var u = urls();
            if (!u.categoryEditUrl) {
                return '';
            }

            var html = '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.categoryEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a> ';
            html += postForm(u.categoryDeleteUrl, { id: row.id },
                'Delete category "' + (row.name || '') + '"? Categories with items or sub-categories cannot be deleted.',
                '<button type="submit" class="btn btn-sm btn-outline-danger" title="Delete"><i class="bi bi-trash"></i></button>');
            return html;
        },
        warehouseActions: function (data, type, row) {
            var u = urls();
            if (!u.warehouseEditUrl) {
                return '';
            }

            var html = '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.warehouseEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a> ';
            html += postForm(u.warehouseDeleteUrl, { id: row.id },
                'Delete warehouse "' + (row.name || '') + '"?',
                '<button type="submit" class="btn btn-sm btn-outline-danger" title="Delete"><i class="bi bi-trash"></i></button>');
            return html;
        },
        supplierActions: function (data, type, row) {
            var u = urls();
            if (!u.supplierEditUrl) {
                return '';
            }

            var html = '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.supplierEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a> ';
            html += postForm(u.supplierDeleteUrl, { id: row.id },
                'Delete supplier "' + (row.name || '') + '"?',
                '<button type="submit" class="btn btn-sm btn-outline-danger" title="Delete"><i class="bi bi-trash"></i></button>');
            return html;
        },
        customerActions: function (data, type, row) {
            var u = urls();
            if (!u.customerEditUrl) {
                return '';
            }

            var html = '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.customerEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i></a> ';
            html += postForm(u.customerDeleteUrl, { id: row.id },
                'Delete customer "' + (row.name || '') + '"?',
                '<button type="submit" class="btn btn-sm btn-outline-danger" title="Delete"><i class="bi bi-trash"></i></button>');
            return html;
        },
        roleActions: function (data, type, row) {
            var u = urls();
            var html = '<a class="btn btn-sm btn-outline-primary" href="' + escapeHtml(u.roleEditUrl) + '/' + row.id +
                '" title="Edit"><i class="bi bi-pencil"></i> Edit</a> ';

            if (row.isSystemRole) {
                html += '<button type="button" class="btn btn-sm btn-outline-secondary" disabled title="System roles cannot be deleted">' +
                    '<i class="bi bi-lock"></i></button>';
            } else {
                html += postForm(u.roleDeleteUrl, { id: row.id },
                    'Delete role "' + (row.name || '') + '"? Users that only had this role will lose access.',
                    '<button type="submit" class="btn btn-sm btn-outline-danger" title="Delete"><i class="bi bi-trash"></i></button>');
            }

            return html;
        },
        auditActions: function () {
            return '<button type="button" class="btn btn-sm btn-outline-secondary js-audit-details">' +
                '<i class="bi bi-eye me-1"></i>Details</button>';
        }
    };

    function initDataTables() {
        if (!window.jQuery || !window.jQuery.fn.dataTable) {
            return;
        }

        var $ = window.jQuery;

        $('table[data-dt-server]').each(function () {
            var table = this;
            var columns = [];

            $(table).find('thead th').each(function () {
                var th = this;
                var data = th.getAttribute('data-data') || '';
                var orderable = th.getAttribute('data-orderable') !== 'false';

                var actionKey = actionUrlKey(data);
                if (actionKey && !urls()[actionKey]) {
                    th.remove();
                    return;
                }

                columns.push({
                    data: data,
                    orderable: orderable,
                    className: th.getAttribute('data-class') || '',
                    defaultContent: '',
                    render: function (cellData, type, row) {
                        var renderer = renderers[data];
                        if (renderer) {
                            // The action columns have no field in the row JSON; their renderer
                            // builds the buttons from the URLs instead of the cell value.
                            return type === 'display' ? renderer(cellData, type, row) : cellData;
                        }

                        if (cellData === null || cellData === undefined) {
                            return '';
                        }
                        if (type !== 'display') {
                            return cellData;
                        }
                        return escapeHtml(cellData);
                    }
                });
            });

            var orderIndex = 0;
            var orderColumn = table.getAttribute('data-order-column');
            if (orderColumn) {
                columns.forEach(function (column, index) {
                    if (column.data === orderColumn) {
                        orderIndex = index;
                    }
                });
            }

            var orderDirection = table.getAttribute('data-order-dir') === 'desc' ? 'desc' : 'asc';
            var ordering = !!orderColumn;

            var dataTable = $(table).DataTable({
                processing: true,
                serverSide: true,
                autoWidth: false,
                ajax: {
                    url: table.getAttribute('data-ajax-url'),
                    type: 'POST',
                    data: function (request) {
                        request.__RequestVerificationToken = ims.antiForgeryToken();

                        document.querySelectorAll('[data-dt-filter]').forEach(function (element) {
                            var key = element.getAttribute('data-dt-filter');
                            if (key === 'search') {
                                request.search = { value: element.value, regex: false };
                            } else {
                                request[key] = element.value;
                            }
                        });
                    }
                },
                columns: columns,
                ordering: ordering,
                order: ordering ? [[orderIndex, orderDirection]] : [],
                pageLength: parseInt(table.getAttribute('data-page-length') || '10', 10),
                lengthMenu: [10, 25, 50, 100],
                layout: {
                    topStart: null,
                    topEnd: null,
                    bottomStart: 'info',
                    bottomEnd: 'paging'
                },
                language: {
                    emptyTable: table.getAttribute('data-empty') || 'No records found.',
                    zeroRecords: table.getAttribute('data-empty') || 'No records found.',
                    processing: '<span class="spinner-border spinner-border-sm me-2"></span>Loading...',
                    info: '_START_ to _END_ of _TOTAL_ entries',
                    infoEmpty: 'No entries',
                    infoFiltered: '(filtered from _MAX_ entries)',
                    lengthMenu: '_MENU_ per page',
                    paginate: { first: '&laquo;', previous: '&lsaquo;', next: '&rsaquo;', last: '&raquo;' }
                }
            });

            table.imsDataTable = dataTable;

            var applyButton = document.getElementById('ims-filter-apply');
            if (applyButton) {
                applyButton.addEventListener('click', function () {
                    dataTable.ajax.reload();
                });
            }

            var searchInput = document.getElementById('ims-filter-search');
            if (searchInput) {
                var searchTimer = null;
                searchInput.addEventListener('input', function () {
                    clearTimeout(searchTimer);
                    searchTimer = setTimeout(function () {
                        dataTable.ajax.reload();
                    }, 300);
                });

                searchInput.addEventListener('keydown', function (event) {
                    if (event.key === 'Enter') {
                        event.preventDefault();
                        clearTimeout(searchTimer);
                        dataTable.ajax.reload();
                    }
                });
            }

            document.querySelectorAll('[data-dt-filter]:not([data-dt-filter="search"])').forEach(function (element) {
                element.addEventListener('change', function () {
                    dataTable.ajax.reload();
                });
            });
        });
    }

    function initToasts() {
        if (!window.bootstrap || !Array.isArray(window.imsToasts)) {
            return;
        }

        var container = document.getElementById('ims-toast-container');
        if (!container) {
            return;
        }

        window.imsToasts.forEach(function (toast) {
            var element = document.createElement('div');
            element.className = 'toast align-items-center text-bg-' + (toast.type || 'secondary') + ' border-0';
            element.setAttribute('role', 'alert');
            element.setAttribute('aria-live', 'assertive');
            element.setAttribute('aria-atomic', 'true');
            element.innerHTML =
                '<div class="d-flex">' +
                '<div class="toast-body"></div>' +
                '<button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button>' +
                '</div>';
            element.querySelector('.toast-body').textContent = toast.message;
            container.appendChild(element);

            new window.bootstrap.Toast(element, { delay: 5000 }).show();
        });
    }

    function initConfirmations() {
        document.addEventListener('submit', function (event) {
            var form = event.target;
            if (!form.matches('form[data-confirm]') || form.dataset.confirmed === 'true') {
                return;
            }

            event.preventDefault();

            if (!window.Swal) {
                if (window.confirm(form.getAttribute('data-confirm'))) {
                    form.dataset.confirmed = 'true';
                    form.requestSubmit();
                }
                return;
            }

            window.Swal.fire({
                title: 'Please confirm',
                text: form.getAttribute('data-confirm'),
                icon: 'warning',
                showCancelButton: true,
                confirmButtonText: 'Yes, continue',
                cancelButtonText: 'Cancel',
                confirmButtonColor: '#dc3545'
            }).then(function (result) {
                if (result.isConfirmed) {
                    form.dataset.confirmed = 'true';
                    form.requestSubmit();
                }
            });
        });
    }

    function initSelect2() {
        if (!window.jQuery || !window.jQuery.fn.select2) {
            return;
        }

        window.jQuery('select.select2').select2({ width: '100%' });
    }

    function initPermissionTree() {
        document.querySelectorAll('[data-permission-group]').forEach(function (group) {
            var key = group.getAttribute('data-permission-group');
            var items = Array.prototype.slice.call(
                document.querySelectorAll('[data-permission-item="' + key + '"]'));

            function sync() {
                var checked = items.filter(function (item) { return item.checked; }).length;
                group.checked = items.length > 0 && checked === items.length;
                group.indeterminate = checked > 0 && checked < items.length;
            }

            group.addEventListener('change', function () {
                items.forEach(function (item) { item.checked = group.checked; });
                sync();
            });

            items.forEach(function (item) {
                item.addEventListener('change', sync);
            });

            sync();
        });
    }

    function initAuditDetails() {
        document.addEventListener('click', function (event) {
            var button = event.target.closest('.js-audit-details');
            if (!button) {
                return;
            }

            var table = button.closest('table');
            if (!table || !table.imsDataTable) {
                return;
            }

            var row = table.imsDataTable.row(button.closest('tr')).data();
            if (!row) {
                return;
            }

            function pretty(json) {
                if (!json) {
                    return '(none)';
                }

                try {
                    return JSON.stringify(JSON.parse(json), null, 2);
                } catch (error) {
                    return String(json);
                }
            }

            var meta = document.getElementById('audit-meta');
            var oldValues = document.getElementById('audit-old');
            var newValues = document.getElementById('audit-new');
            var modalElement = document.getElementById('audit-modal');
            if (!meta || !oldValues || !newValues || !modalElement) {
                return;
            }

            meta.textContent = [row.userName || '(unknown)', row.action, row.entityName + ' #' + row.entityId,
                row.timestampUtc ? new Date(row.timestampUtc).toLocaleString('en-GB') : '']
                .filter(Boolean).join(' • ');
            oldValues.textContent = pretty(row.oldValues);
            newValues.textContent = pretty(row.newValues);

            window.bootstrap.Modal.getOrCreateInstance(modalElement).show();
        });
    }

    function initItemUomRows() {
        var container = document.getElementById('ims-item-uoms');
        if (!container) {
            return;
        }

        var template = document.getElementById('ims-item-uom-template');
        var rows = container.querySelector('tbody');
        var addButton = document.getElementById('ims-item-uom-add');
        if (!template || !rows) {
            return;
        }

        function reindex() {
            var rowList = Array.prototype.slice.call(rows.querySelectorAll('tr[data-item-uom-row]'));
            rowList.forEach(function (row, index) {
                Array.prototype.forEach.call(row.querySelectorAll('[data-field]'), function (field) {
                    field.name = 'UomConversions[' + index + '].' + field.getAttribute('data-field');
                });
            });
        }

        function initSelects(row) {
            if (!window.jQuery || !window.jQuery.fn.select2) {
                return;
            }

            Array.prototype.forEach.call(row.querySelectorAll('select.ims-uom-select'), function (select) {
                window.jQuery(select).select2({ width: '100%' });
            });
        }

        Array.prototype.forEach.call(rows.querySelectorAll('tr[data-item-uom-row]'), initSelects);
        reindex();

        if (addButton) {
            addButton.addEventListener('click', function () {
                var wrapper = document.createElement('tbody');
                wrapper.innerHTML = template.innerHTML.trim();
                var row = wrapper.firstElementChild;
                if (!row) {
                    return;
                }

                rows.appendChild(row);
                initSelects(row);
                reindex();
            });
        }

        rows.addEventListener('click', function (event) {
            var button = event.target.closest('.ims-item-uom-remove');
            if (!button) {
                return;
            }

            var row = button.closest('tr[data-item-uom-row]');
            if (row) {
                row.remove();
                reindex();
            }
        });
    }

    function initRequestLoader() {
        if (!document.body) {
            return;
        }

        var bar = document.createElement('div');
        bar.className = 'ims-loading-bar';
        bar.setAttribute('aria-hidden', 'true');
        document.body.appendChild(bar);

        var overlay = document.createElement('div');
        overlay.className = 'ims-loading-overlay';
        overlay.innerHTML =
            '<div class="ims-loading-card" role="status" aria-live="polite">' +
            '<span class="spinner-border text-primary" aria-hidden="true"></span>' +
            '<span class="ims-loading-text">Working…</span>' +
            '</div>';
        document.body.appendChild(overlay);

        var overlayText = overlay.querySelector('.ims-loading-text');
        var overlayTimer = null;
        var busy = false;

        function start(message, trigger) {
            if (busy) {
                return;
            }

            busy = true;
            overlayText.textContent = message || 'Working…';
            document.body.classList.add('ims-busy');

            // Fast requests never flash the overlay; the top bar still shows immediately.
            overlayTimer = window.setTimeout(function () {
                if (busy) {
                    overlay.classList.add('is-visible');
                }
            }, 150);

            if (trigger && trigger.tagName === 'BUTTON' && !trigger.disabled) {
                trigger.setAttribute('data-ims-busy', 'true');
                trigger.disabled = true;
            }
        }

        function reset() {
            busy = false;
            window.clearTimeout(overlayTimer);
            document.body.classList.remove('ims-busy');
            overlay.classList.remove('is-visible');

            Array.prototype.forEach.call(
                document.querySelectorAll('[data-ims-busy="true"]'),
                function (button) {
                    button.removeAttribute('data-ims-busy');
                    button.disabled = false;
                });
        }

        document.addEventListener('submit', function (event) {
            if (event.defaultPrevented) {
                return;
            }

            var form = event.target;
            if (!form || form.tagName !== 'FORM') {
                return;
            }

            var trigger = event.submitter || window.imsPendingTrigger || null;
            window.imsPendingTrigger = null;

            start(form.getAttribute('data-loading-text') || 'Saving…', trigger);
        });

        document.addEventListener('click', function (event) {
            if (event.defaultPrevented || event.button !== 0
                || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
                return;
            }

            var link = event.target.closest ? event.target.closest('a[href]') : null;
            if (!link || link.target === '_blank' || link.hasAttribute('download')
                || link.hasAttribute('data-no-loader')) {
                return;
            }

            var href = link.getAttribute('href');
            if (!href || href.charAt(0) === '#' || href.indexOf('javascript:') === 0) {
                return;
            }

            start(link.getAttribute('data-loading-text') || 'Loading…', null);
        });

        // Restoring a page from the back/forward cache must not leave the overlay visible.
        window.addEventListener('pageshow', reset);

        window.imsSetPendingTrigger = function (element) {
            window.imsPendingTrigger = element;
        };

        window.imsResetLoading = reset;
    }

    function initThemeToggle() {
        var toggle = document.getElementById('ims-theme-toggle');
        var icon = document.getElementById('ims-theme-icon');
        var label = document.getElementById('ims-theme-label');

        function currentTheme() {
            return document.documentElement.getAttribute('data-bs-theme') === 'dark' ? 'dark' : 'light';
        }

        function applyTheme(theme) {
            var next = theme === 'dark' ? 'dark' : 'light';
            document.documentElement.setAttribute('data-bs-theme', next);

            try {
                localStorage.setItem('ims-theme', next);
            } catch (e) { }

            if (icon) {
                icon.className = next === 'dark' ? 'bi bi-sun' : 'bi bi-moon-stars';
            }

            if (label) {
                label.textContent = next === 'dark' ? 'Light' : 'Dark';
            }

            if (toggle) {
                var title = next === 'dark' ? 'Switch to light mode' : 'Switch to dark mode';
                toggle.setAttribute('title', title);
                toggle.setAttribute('aria-label', title);
            }
        }

        applyTheme(currentTheme());

        if (toggle) {
            toggle.addEventListener('click', function () {
                applyTheme(currentTheme() === 'dark' ? 'light' : 'dark');
            });
        }
    }

    ims.formatMoney = function (value) {
        var number = Number(value);
        if (isNaN(number)) {
            number = 0;
        }
        return number.toLocaleString('en-US', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    };

    ims.formatQty = function (value) {
        var number = Number(value);
        if (isNaN(number)) {
            number = 0;
        }
        return number.toLocaleString('en-US', {
            minimumFractionDigits: 0,
            maximumFractionDigits: 4
        });
    };

    function normalizeDecimalInputStep(input) {
        if (!input || input.tagName !== 'INPUT' || input.type !== 'number') {
            return false;
        }

        var stepAttr = (input.getAttribute('step') || '').trim();
        if (stepAttr.indexOf('.') !== -1) {
            input.dataset.decimalStep = '1';
            input.setAttribute('step', 'any');
            return true;
        }

        return input.dataset.decimalStep === '1' || stepAttr === 'any';
    }

    function initDecimalArrowStep() {
        document.querySelectorAll('input[type="number"][step*="."]').forEach(normalizeDecimalInputStep);

        document.addEventListener('pointerdown', function (event) {
            normalizeDecimalInputStep(event.target);
        }, true);

        document.addEventListener('focusin', function (event) {
            normalizeDecimalInputStep(event.target);
        }, true);

        document.addEventListener('keydown', function (event) {
            if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') {
                return;
            }

            var target = event.target;
            if (!target || target.tagName !== 'INPUT' || target.type !== 'number' || target.readOnly || target.disabled) {
                return;
            }

            if (!normalizeDecimalInputStep(target)) {
                return;
            }

            event.preventDefault();

            var delta = event.key === 'ArrowUp' ? 1 : -1;
            var raw = target.value.trim();
            var current = raw === '' ? 0 : parseFloat(raw);
            if (isNaN(current)) {
                current = 0;
            }

            var next = current + delta;

            var minAttr = target.getAttribute('min');
            if (minAttr !== null && minAttr !== '') {
                var minVal = parseFloat(minAttr);
                if (!isNaN(minVal) && next < minVal) {
                    next = minVal;
                }
            }

            var maxAttr = target.getAttribute('max');
            if (maxAttr !== null && maxAttr !== '') {
                var maxVal = parseFloat(maxAttr);
                if (!isNaN(maxVal) && next > maxVal) {
                    next = maxVal;
                }
            }

            var decimals = 0;
            var dotIdx = raw.indexOf('.');
            if (dotIdx !== -1) {
                decimals = Math.min(6, raw.length - dotIdx - 1);
            }
            var factor = Math.pow(10, decimals);
            next = Math.round(next * factor) / factor;

            target.value = decimals > 0 ? next.toFixed(decimals) : String(next);
            target.dispatchEvent(new Event('input', { bubbles: true }));
            target.dispatchEvent(new Event('change', { bubbles: true }));
        });
    }

    function initFakeFields() {
        document.querySelectorAll('.ims-fake-field').forEach(function (el) {
            if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') {
                el.readOnly = true;
            }
            el.setAttribute('tabindex', '-1');
            el.setAttribute('aria-disabled', 'true');
        });
    }

    function initSidebarState() {
        var sidebar = document.querySelector('.app-sidebar');
        var hoverTimer = null;

        var clearHoverOpen = function () {
            if (hoverTimer) {
                clearTimeout(hoverTimer);
                hoverTimer = null;
            }
            document.body.classList.remove('ims-sidebar-hover-open');
        };

        if (sidebar) {
            sidebar.addEventListener('mouseenter', function () {
                if (window.innerWidth < 992 || !document.body.classList.contains('sidebar-collapse')) {
                    return;
                }
                if (hoverTimer) {
                    clearTimeout(hoverTimer);
                }
                hoverTimer = setTimeout(function () {
                    if (window.innerWidth >= 992 && document.body.classList.contains('sidebar-collapse')) {
                        document.body.classList.add('ims-sidebar-hover-open');
                    }
                }, 500);
            });

            sidebar.addEventListener('mouseleave', clearHoverOpen);
        }

        document.querySelectorAll('[data-lte-toggle="sidebar"]').forEach(function (btn) {
            btn.addEventListener('click', clearHoverOpen);
        });

        var saveState = function () {
            if (window.innerWidth < 992) {
                return;
            }
            try {
                var collapsed = document.body.classList.contains('sidebar-collapse');
                localStorage.setItem('ims-sidebar-collapsed', collapsed ? 'true' : 'false');
            } catch (e) { }
        };

        if (typeof MutationObserver !== 'undefined') {
            var observer = new MutationObserver(function (mutations) {
                for (var i = 0; i < mutations.length; i++) {
                    if (mutations[i].attributeName === 'class') {
                        saveState();
                        break;
                    }
                }
            });
            observer.observe(document.body, { attributes: true, attributeFilter: ['class'] });
        }
    }

    function init() {
        initThemeToggle();
        initSidebarState();
        initToasts();
        initConfirmations();
        initRequestLoader();
        initSelect2();
        initPermissionTree();
        initDataTables();
        initAuditDetails();
        initItemUomRows();
        initDecimalArrowStep();
        initFakeFields();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
