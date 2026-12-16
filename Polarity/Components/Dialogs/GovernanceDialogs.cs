using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>Inspects the full immutable audit log, approval history, and stock movements for one transaction/entity.</summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public sealed class TransactionTimelineDialog : DialogBase
    {
        private readonly OperationsApiService _api = new();
        private readonly string _entityType;
        private readonly string _entityId;
        private readonly string? _txRef;

        private readonly Label _lblHeader;
        private readonly DataGridView _dgvAudit = UiKit.Grid();
        private readonly DataGridView _dgvApproval = UiKit.Grid();
        private readonly DataGridView _dgvStock = UiKit.Grid();

        public TransactionTimelineDialog(string entityType, string entityId, string? transactionRef = null)
            : base($"Transaction History — {transactionRef ?? $"{entityType} #{entityId}"}", 960, 620)
        {
            _entityType = entityType;
            _entityId = entityId;
            _txRef = transactionRef;

            _lblHeader = UiKit.Label("Loading transaction history…", 9.5f, Theme.Muted, true);
            _lblHeader.Dock = DockStyle.Top;
            _lblHeader.Height = 28;

            var tabs = new TabControl { Dock = DockStyle.Fill, Font = Theme.Body };
            var tabAudit = new TabPage("Audit Trail Events") { BackColor = Theme.Card };
            var tabApproval = new TabPage("Approval Decision History") { BackColor = Theme.Card };
            var tabStock = new TabPage("Stock Movements") { BackColor = Theme.Card };

            _dgvAudit.Columns.Add("Time", "Timestamp");
            _dgvAudit.Columns.Add("User", "User");
            _dgvAudit.Columns.Add("Mod", "Module");
            _dgvAudit.Columns.Add("Action", "Action");
            _dgvAudit.Columns.Add("Old", "Old Values");
            _dgvAudit.Columns.Add("New", "New Values");
            _dgvAudit.Columns.Add("Reason", "Reason / Details");
            UiKit.ConfigureAuditGrid(_dgvAudit,
                ("Time", 95f, 120, false),
                ("User", 95f, 100, true),
                ("Mod", 75f, 80, false),
                ("Action", 105f, 100, true),
                ("Old", 190f, 165, true),
                ("New", 190f, 165, true),
                ("Reason", 130f, 120, true));
            UiKit.EnableRowDetailPreview(_dgvAudit, "Audit Trail Entry");
            tabAudit.Controls.Add(_dgvAudit);

            _dgvApproval.Columns.Add("Time", "Timestamp");
            _dgvApproval.Columns.Add("Stage", "Stage");
            _dgvApproval.Columns.Add("Approver", "Approver (Role)");
            _dgvApproval.Columns.Add("Action", "Decision");
            _dgvApproval.Columns.Add("Transition", "Status Transition");
            _dgvApproval.Columns.Add("Dur", "Duration (h)");
            _dgvApproval.Columns.Add("Remarks", "Remarks");
            tabApproval.Controls.Add(_dgvApproval);

            _dgvStock.Columns.Add("Time", "Date");
            _dgvStock.Columns.Add("Type", "Movement");
            _dgvStock.Columns.Add("Prod", "Product");
            _dgvStock.Columns.Add("Qty", "Qty Change");
            _dgvStock.Columns.Add("After", "Stock After");
            _dgvStock.Columns.Add("By", "Performed By");
            _dgvStock.Columns.Add("Notes", "Notes");
            tabStock.Controls.Add(_dgvStock);

            tabs.TabPages.AddRange(new[] { tabAudit, tabApproval, tabStock });

            var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy };
            wrap.Controls.Add(tabs);
            wrap.Controls.Add(_lblHeader);
            Body.Controls.Add(wrap);

            AddFooterButton("Export PDF", ButtonKind.Primary, (_, _) =>
            {
                try
                {
                    var activeGrid = tabs.SelectedTab == tabApproval ? _dgvApproval
                        : tabs.SelectedTab == tabStock ? _dgvStock
                        : _dgvAudit;
                    ReportExport.ExportGridPdf(this, activeGrid, $"Transaction History - {_txRef ?? _entityType}", $"Recorded up to {DateTime.Now:yyyy-MM-dd}");
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to export timeline PDF.", ex); }
            }, 130);
            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());
            Load += async (_, _) => await LoadTimelineAsync();
        }

        private async Task LoadTimelineAsync()
        {
            try
            {
                var tl = await _api.GetTransactionTimelineAsync(_entityType, _entityId, _txRef);
                _lblHeader.Text = $"{tl.EntityType} #{tl.EntityId}" +
                    (string.IsNullOrWhiteSpace(tl.TransactionReference) ? "" : $"  •  Ref: {tl.TransactionReference}") +
                    $"  •  {tl.AuditEntries.Count} audit event(s), {tl.ApprovalHistory.Count} approval step(s), {tl.StockMovements.Count} stock movement(s)";

                _dgvAudit.Rows.Clear();
                foreach (var a in tl.AuditEntries)
                {
                    _dgvAudit.Rows.Add(
                        a.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                        a.UserName ?? "—",
                        a.Module,
                        a.Action,
                        UiKit.FormatAuditValues(a.OldValues),
                        UiKit.FormatAuditValues(a.NewValues),
                        !string.IsNullOrWhiteSpace(a.Reason) ? $"{a.Reason} | {a.Details}" : (a.Details ?? "—"));
                }

                _dgvApproval.Rows.Clear();
                foreach (var h in tl.ApprovalHistory)
                {
                    _dgvApproval.Rows.Add(
                        h.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        $"Stage {h.Stage}",
                        $"{h.ApproverName} ({h.ApproverRole})",
                        h.Action,
                        $"{h.PreviousStatus} → {h.NewStatus}",
                        h.DurationHours.ToString("0.##"),
                        h.Remarks ?? "—");
                }

                _dgvStock.Rows.Clear();
                foreach (var s in tl.StockMovements)
                {
                    _dgvStock.Rows.Add(
                        s.MovementDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        s.MovementType,
                        s.ProductName,
                        s.Quantity >= 0 ? $"+{s.Quantity:0.##}" : s.Quantity.ToString("0.##"),
                        s.QuantityAfter.ToString("0.##"),
                        s.PerformedBy ?? "—",
                        s.Notes ?? "—");
                }
            }
            catch (Exception ex)
            {
                _lblHeader.Text = "Failed loading timeline: " + ex.Message;
            }
        }
    }

    /// <summary>Centralized multi-module Approval Inbox & History dialog for Managers and Administrators.</summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public sealed class ApprovalInboxDialog : DialogBase
    {
        private readonly OperationsApiService _api = new();
        private readonly ComboBox _cboModule = UiKit.Combo(175);
        private readonly ComboBox _cboStatus = UiKit.Combo(175);
        private readonly CheckBox _chkOverdue = new() { Text = "Overdue Only (>48h)", ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(8, 8, 8, 0) };
        private readonly Label _lblStats = UiKit.Label("Loading approvals summary…", 9f, Theme.Gold, true);
        private readonly DataGridView _grid = UiKit.Grid();

        public ApprovalInboxDialog(string? initialModule = null, string? initialStatus = null, bool overdueOnly = false)
            : base("Centralized Approval Inbox & History", 1040, 650)
        {
            _cboModule.Items.AddRange(new object[] { "All", "Procurement", "Leave & Attendance", "Payroll" });
            _cboModule.SelectedItem = !string.IsNullOrWhiteSpace(initialModule) && _cboModule.Items.Contains(initialModule)
                ? initialModule
                : "All";
            _cboStatus.Items.AddRange(new object[] { "All", ApprovalStatuses.Pending, ApprovalStatuses.UnderReview, ApprovalStatuses.Approved, ApprovalStatuses.Rejected, ApprovalStatuses.ReturnedForCorrection, ApprovalStatuses.Completed });
            _cboStatus.SelectedItem = !string.IsNullOrWhiteSpace(initialStatus) && _cboStatus.Items.Contains(initialStatus)
                ? initialStatus
                : "All";
            _chkOverdue.Checked = overdueOnly;

            _cboModule.SelectedIndexChanged += async (_, _) => await LoadInboxAsync();
            _cboStatus.SelectedIndexChanged += async (_, _) => await LoadInboxAsync();
            _chkOverdue.CheckedChanged += async (_, _) => await LoadInboxAsync();

            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.Navy,
                Padding = new Padding(0, 0, 0, 8),
                Margin = new Padding(0, 0, 0, 6)
            };
            topBar.Controls.Add(_cboModule);
            topBar.Controls.Add(_cboStatus);
            topBar.Controls.Add(_chkOverdue);
            topBar.Controls.Add(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadInboxAsync()));
            _lblStats.UseMnemonic = false;
            _lblStats.Margin = new Padding(4, 10, 0, 0);
            _lblStats.MaximumSize = new Size(960, 0);
            topBar.Controls.Add(_lblStats);

            _grid.Columns.Add("Ref", "Reference #");
            _grid.Columns.Add("Mod", "Module");
            _grid.Columns.Add("Title", "Title / Summary");
            _grid.Columns.Add("ReqBy", "Requested By");
            _grid.Columns.Add("Resp", "Responsible Role");
            _grid.Columns.Add("Age", "Pending (h)");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Approve", "", 82));
            _grid.Columns.Add(UiKit.GridButton("Return", "", 76));
            _grid.Columns.Add(UiKit.GridButton("Reject", "", 76));
            _grid.Columns.Add(UiKit.GridButton("History", "History", 76));
            _grid.CellContentClick += OnGridClick;

            var wrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            wrap.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            wrap.Controls.Add(topBar, 0, 0);
            wrap.Controls.Add(_grid, 0, 1);
            Body.Controls.Add(wrap);

            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.OK);
            Load += async (_, _) => await LoadInboxAsync();
        }

        private async Task LoadInboxAsync()
        {
            try
            {
                string? mod = _cboModule.SelectedItem?.ToString();
                string? st = _cboStatus.SelectedItem?.ToString();
                var inboxTask = _api.GetApprovalsInboxAsync(mod, st, null, _chkOverdue.Checked);
                var sumTask = _api.GetApprovalsSummaryAsync();
                await Task.WhenAll(inboxTask, sumTask);

                var s = sumTask.Result;
                _lblStats.Text = $"Submitted: {s.TotalSubmitted}  •  Pending: {s.Pending} (Overdue: {s.OverdueCount})  •  Approved: {s.Approved}  •  Rejected/Returned: {s.Rejected + s.Returned}  •  Avg Decision: {s.AverageApprovalHours:0.#}h";

                _grid.Rows.Clear();
                foreach (var item in inboxTask.Result)
                {
                    bool actionable = item.Status is ApprovalStatuses.Pending or ApprovalStatuses.UnderReview or ApprovalStatuses.ReturnedForCorrection
                                      && item.EntityType != "PayrollPeriod";
                    string overdueTag = item.IsOverdue ? $" ({item.PendingHours:0.#}h OVERDUE)" : $"{item.PendingHours:0.#}h";
                    int idx = _grid.Rows.Add(
                        item.TransactionReference,
                        item.Module,
                        item.Title,
                        item.RequestedBy,
                        $"Stage {item.CurrentStage}/{item.TotalStages} ({item.CurrentResponsibleRole})",
                        overdueTag,
                        item.Status,
                        actionable ? "Approve" : "—",
                        actionable ? "Return" : "—",
                        actionable ? "Reject" : "—",
                        "History");
                    _grid.Rows[idx].Tag = item;
                    if (item.IsOverdue)
                        _grid.Rows[idx].Cells["Age"].Style.ForeColor = Theme.Danger;
                }
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to load approval inbox.", ex); }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not ApprovalRequestItemDto item) return;
            string col = _grid.Columns[e.ColumnIndex].Name;

            if (col == "History")
            {
                using var dlg = new TransactionTimelineDialog(item.EntityType, item.EntityId, item.TransactionReference);
                dlg.ShowDialog(this);
                return;
            }

            if (item.EntityType == "PayrollPeriod")
            {
                Dialogs.Info(this, "Payroll approval & release is performed inside Payroll Management.");
                return;
            }

            if (item.Status is not (ApprovalStatuses.Pending or ApprovalStatuses.UnderReview or ApprovalStatuses.ReturnedForCorrection))
                return;

            string? remarks = null;
            if (col == "Approve")
            {
                if (!Dialogs.Confirm(this, $"Approve {item.TransactionReference} ({item.Title})?")) return;
                remarks = Dialogs.Prompt(this, "Approval Remarks (Optional)", "Optional approval note:");
            }
            else if (col is "Return" or "Reject")
            {
                remarks = Dialogs.Prompt(this, $"{col} {item.TransactionReference}", $"Enter required reason/remarks to {col.ToLowerInvariant()}:");
                if (string.IsNullOrWhiteSpace(remarks))
                {
                    if (remarks != null) Dialogs.Warn(this, "Remarks are required when returning or rejecting.");
                    return;
                }
            }
            else return;

            try
            {
                await _api.DecideApprovalAsync(item.EntityType, item.EntityId, col, remarks);
                Dialogs.Info(this, $"{item.TransactionReference} updated.");
                await LoadInboxAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Decision failed.", ex); }
        }
    }
}

