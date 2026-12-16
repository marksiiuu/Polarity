using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class SettingsPage : PageBase
    {
        private readonly OperationsApiService _opsApi = new();
        private readonly Func<string[], Task>? _onSubscriptionUpgraded;

        private readonly Label _lblPlanVal, _lblPlanCap;
        private readonly Label _lblPriceVal, _lblPriceCap;
        private readonly Label _lblSeatsVal, _lblSeatsCap;
        private readonly Label _lblModVal, _lblModCap;

        private readonly Label _lblUpgradeBanner;
        private readonly TableLayoutPanel _planCardsGrid;
        private readonly Label _lblSysInfo;

        private readonly InventoryApiService _invApi = new();
        private Label _lblThreshScope = null!;
        private TextBox _txtThreshSearch = null!;
        private NumericUpDown _numDefaultThreshold = null!;
        private CheckBox _chkOnlyZero = null!;
        private Button _btnApplyDefault = null!;
        private Button _btnSaveThresholds = null!;
        private DataGridView _threshGrid = null!;
        private readonly List<ThresholdRowState> _thresholdRows = new();
        private decimal _loadedDefaultThreshold = 10m;

        private TenantSubscriptionOverviewDto? _overview;

        public SettingsPage(Func<string[], Task>? onSubscriptionUpgraded = null)
            : base("Settings", "Subscription plan, module entitlements, and system configuration.")
        {
            _onSubscriptionUpgraded = onSubscriptionUpgraded;

            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync()));

            SetCards(
                UiKit.SummaryCard("Current Plan", out _lblPlanVal, out _lblPlanCap, Theme.Gold),
                UiKit.SummaryCard("Subscription Rate", out _lblPriceVal, out _lblPriceCap, Theme.Info),
                UiKit.SummaryCard("User Seats", out _lblSeatsVal, out _lblSeatsCap, Theme.Success),
                UiKit.SummaryCard("Enabled Modules", out _lblModVal, out _lblModCap, Theme.Gold));

            var scrollHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Navy
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var plansSection = UiKit.Section(
                "Subscription Plans & Upgrades",
                "View your current tier or upgrade your organization plan to unlock higher capacity and enterprise modules.",
                out var plansBody);
            plansSection.Dock = DockStyle.Top;
            plansSection.Height = 425;
            plansSection.Margin = new Padding(0, 0, 0, 14);

            _lblUpgradeBanner = new Label
            {
                Dock = DockStyle.Top,
                Height = 34,
                Font = Theme.Font(9.5f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 0, 12, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Text = "Loading subscription details..."
            };

            _planCardsGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Theme.Card,
                Padding = new Padding(0, 10, 0, 0),
                Margin = Padding.Empty
            };
            for (int i = 0; i < 3; i++)
                _planCardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
            _planCardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            plansBody.Controls.Add(_planCardsGrid);
            plansBody.Controls.Add(_lblUpgradeBanner);

            var sysSection = UiKit.Section(
                "System & Tenant Configuration",
                "Application runtime, authentication context, and active module access.",
                out var sysBody);
            sysSection.Dock = DockStyle.Top;
            sysSection.Height = 250;
            sysSection.Margin = new Padding(0, 0, 0, 10);

            _lblSysInfo = new Label
            {
                Dock = DockStyle.Fill,
                Font = Theme.Font(10f),
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Padding = new Padding(0, 6, 0, 0),
                UseMnemonic = false,
                Text = BuildSystemInfoText(null)
            };
            sysBody.Controls.Add(_lblSysInfo);

            var threshSection = BuildLowStockThresholdSection();

            stack.Controls.Add(plansSection, 0, 0);
            stack.Controls.Add(threshSection, 0, 1);
            stack.Controls.Add(sysSection, 0, 2);
            scrollHost.Controls.Add(stack);

            SetContent(scrollHost);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading subscription plan and settings...");
            try
            {
                var overviewTask = _opsApi.GetTenantSubscriptionAsync();
                var productsTask = _invApi.GetProductsAsync();
                var inventoryTask = _invApi.GetInventoryAsync(Session.ActiveBranchId);
                var defaultThreshTask = _invApi.GetDefaultThresholdAsync(Session.ActiveBranchId);
                await Task.WhenAll(overviewTask, productsTask, inventoryTask, defaultThreshTask);

                _overview = overviewTask.Result;
                RenderOverview(_overview);
                LoadThresholdState(productsTask.Result, inventoryTask.Result, defaultThreshTask.Result);
                HideState();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load settings: " + ex.Message, LoadAsync);
            }
        }

        private void RenderOverview(TenantSubscriptionOverviewDto overview)
        {
            _lblPlanVal.Text = overview.CurrentPlan;
            _lblPlanCap.Text = $"{overview.Status} • {overview.BillingCycle} billing";

            decimal displayRate = overview.BillingCycle.Equals("Annual", StringComparison.OrdinalIgnoreCase)
                ? overview.MonthlyPrice * 12m
                : overview.MonthlyPrice;
            _lblPriceVal.Text = Theme.Money(overview.MonthlyPrice) + "/mo";
            _lblPriceCap.Text = overview.BillingCycle.Equals("Annual", StringComparison.OrdinalIgnoreCase)
                ? $"{Theme.Money(displayRate)}/yr • Renews {overview.RenewalDate.ToLocalTime():MMM dd, yyyy}"
                : $"Renews {overview.RenewalDate.ToLocalTime():MMM dd, yyyy}";

            int remainingSeats = Math.Max(0, overview.MaxUsers - overview.ActiveUsers);
            _lblSeatsVal.Text = $"{overview.ActiveUsers} / {overview.MaxUsers}";
            _lblSeatsCap.Text = $"{remainingSeats} user seat(s) remaining";

            _lblModVal.Text = overview.EnabledModules.Count.ToString();
            _lblModCap.Text = overview.IsTopPlan ? "Highest plan active" : "Upgrade unlocks more modules";

            bool canSelfUpgrade = !overview.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase)
                && !overview.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase);

            if (!canSelfUpgrade)
            {
                _lblUpgradeBanner.ForeColor = Theme.Danger;
                _lblUpgradeBanner.Text = $"⚠ Subscription status is {overview.Status}. Plan upgrades are disabled until reactivated by Platform Support.";
            }
            else if (overview.IsTopPlan)
            {
                _lblUpgradeBanner.ForeColor = Theme.Success;
                _lblUpgradeBanner.Text = $"✓ You are already on the top tier ({SubscriptionPlans.MediumEnterprise}). All enterprise modules and maximum features are active.";
            }
            else
            {
                var nextPlan = overview.Plans.FirstOrDefault(p => p.CanUpgradeTo);
                _lblUpgradeBanner.ForeColor = Theme.Gold;
                _lblUpgradeBanner.Text = nextPlan != null
                    ? $"★ Upgrades apply immediately and keep your existing data intact. Next available tier: {nextPlan.PlanName} ({Theme.Money(nextPlan.MonthlyPrice)}/mo)."
                    : "Choose a higher plan below to expand your ERP capabilities.";
            }

            _planCardsGrid.SuspendLayout();
            var oldCards = _planCardsGrid.Controls.Cast<Control>().ToList();
            _planCardsGrid.Controls.Clear();
            foreach (var old in oldCards) old.Dispose();

            for (int i = 0; i < overview.Plans.Count && i < 3; i++)
            {
                var card = BuildPlanCard(overview, overview.Plans[i], canSelfUpgrade, i == 2);
                _planCardsGrid.Controls.Add(card, i, 0);
            }
            _planCardsGrid.ResumeLayout();

            _lblSysInfo.Text = BuildSystemInfoText(overview);
        }

        private Panel BuildPlanCard(
            TenantSubscriptionOverviewDto overview,
            PlanUpgradeOptionDto plan,
            bool accountEligibleForUpgrade,
            bool isLastColumn)
        {
            Color accent = plan.IsCurrentPlan
                ? Theme.Success
                : plan.CanUpgradeTo ? Theme.Gold : Theme.Border;

            var outer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.CardAlt,
                Margin = new Padding(0, 0, isLastColumn ? 0 : 12, 0),
                Padding = Padding.Empty
            };

            var topBar = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = accent };
            var content = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.CardAlt,
                Padding = new Padding(16, 12, 16, 12)
            };

            var topHeader = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Theme.CardAlt };
            var lblName = UiKit.Label(plan.PlanName, 12.5f, Theme.Text, true);
            lblName.UseMnemonic = false;
            lblName.Location = new Point(0, 2);

            string badgeText = plan.IsCurrentPlan
                ? "CURRENT"
                : plan.CanUpgradeTo ? "UPGRADE" : "INCLUDED";
            Color badgeColor = plan.IsCurrentPlan
                ? Theme.Success
                : plan.CanUpgradeTo ? Theme.Gold : Theme.Muted;
            var lblBadge = new Label
            {
                Text = badgeText,
                Dock = DockStyle.Right,
                Width = 78,
                TextAlign = ContentAlignment.MiddleRight,
                Font = Theme.Font(8f, FontStyle.Bold),
                ForeColor = badgeColor,
                BackColor = Theme.CardAlt
            };
            topHeader.Controls.Add(lblName);
            topHeader.Controls.Add(lblBadge);

            var lblPrice = new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.Font(11f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.CardAlt,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Text = $"{Theme.Money(plan.MonthlyPrice)} / mo   •   Up to {plan.DefaultMaxUsers} users"
            };

            var lblDesc = new Label
            {
                Dock = DockStyle.Top,
                Height = 48,
                Font = Theme.Font(9f),
                ForeColor = Theme.Muted,
                BackColor = Theme.CardAlt,
                Padding = new Padding(0, 4, 0, 4),
                UseMnemonic = false,
                Text = plan.Description
            };

            string moduleSummary = plan.IsCurrentPlan
                ? "Active modules: " + string.Join(", ", overview.EnabledModules.Select(FormatModuleName))
                : plan.CanUpgradeTo
                    ? (plan.NewlyUnlockedModules.Count > 0
                        ? "Newly unlocked: " + string.Join(", ", plan.NewlyUnlockedModules.Select(FormatModuleName))
                        : "Includes higher user seat capacity (" + plan.DefaultMaxUsers + " users) and full tier entitlements.")
                    : "Included in your current tier. Downgrades are managed by Platform Support.";

            var lblModules = new Label
            {
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.8f),
                ForeColor = plan.CanUpgradeTo ? Theme.Text : Theme.Muted,
                BackColor = Theme.CardAlt,
                Padding = new Padding(0, 6, 0, 6),
                UseMnemonic = false,
                Text = moduleSummary
            };

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                BackColor = Theme.CardAlt,
                Padding = new Padding(0, 6, 0, 0)
            };

            if (plan.CanUpgradeTo)
            {
                string shortPlan = plan.PlanName.Replace(" Enterprise", "");
                var btnUpgrade = UiKit.Button($"Upgrade to {shortPlan}", ButtonKind.Primary, 0, async (_, _) =>
                    await OpenUpgradeDialogAsync(overview, plan));
                btnUpgrade.Dock = DockStyle.Fill;
                btnUpgrade.Margin = Padding.Empty;
                btnUpgrade.Enabled = accountEligibleForUpgrade;
                footer.Controls.Add(btnUpgrade);
            }
            else if (plan.IsCurrentPlan)
            {
                var btnCurrent = UiKit.Button("✓ Current Plan", ButtonKind.Secondary, 0);
                btnCurrent.Dock = DockStyle.Fill;
                btnCurrent.Margin = Padding.Empty;
                btnCurrent.Enabled = false;
                footer.Controls.Add(btnCurrent);
            }
            else
            {
                var lblLower = new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = Theme.Font(8.8f, FontStyle.Italic),
                    ForeColor = Theme.Muted,
                    BackColor = Theme.CardAlt,
                    Text = "Already covered by your plan"
                };
                footer.Controls.Add(lblLower);
            }

            content.Controls.Add(lblModules);
            content.Controls.Add(lblDesc);
            content.Controls.Add(lblPrice);
            content.Controls.Add(topHeader);
            content.Controls.Add(footer);

            outer.Controls.Add(content);
            outer.Controls.Add(topBar);
            return outer;
        }

        private async Task OpenUpgradeDialogAsync(TenantSubscriptionOverviewDto overview, PlanUpgradeOptionDto targetPlan)
        {
            using var dlg = new UpgradeSubscriptionDialog(_opsApi, overview, targetPlan);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.Result == null)
                return;

            var res = dlg.Result;
            if (_onSubscriptionUpgraded != null)
                await _onSubscriptionUpgraded(res.EnabledModules.ToArray());

            string unlocked = res.NewlyUnlockedModules.Count > 0
                ? string.Join(", ", res.NewlyUnlockedModules.Select(FormatModuleName))
                : "Updated seat capacity & subscription tier";

            Dialogs.Info(
                this,
                $"Your organization has been upgraded from {res.PreviousPlan} to {res.NewPlan}.\n\n" +
                $"New Rate: {Theme.Money(res.MonthlyPrice)}/mo\n" +
                $"Seat Limit: {res.MaxUsers} users\n" +
                $"Next Renewal: {res.RenewalDate.ToLocalTime():MMM dd, yyyy}\n" +
                $"Unlocked: {unlocked}",
                "Subscription Upgraded");

            await LoadAsync();
        }

        private Panel BuildLowStockThresholdSection()
        {
            var section = UiKit.Section(
                "Low Stock Threshold Settings",
                "Configure minimum stock thresholds used for Low Stock alerts (edited directly per product or applied in bulk).",
                out var body);
            section.Dock = DockStyle.Top;
            section.Height = 390;
            section.Margin = new Padding(0, 0, 0, 14);

            bool canEdit = Session.IsAdminOrAbove;

            _lblThreshScope = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Font = Theme.Font(9f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.Card,
                UseMnemonic = false,
                Text = GetScopeBannerText()
            };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = Theme.Card,
                Padding = new Padding(0, 4, 0, 8),
                Margin = Padding.Empty
            };

            _txtThreshSearch = UiKit.SearchBox("Search product code or name...", 220);
            _txtThreshSearch.TextChanged += (_, _) => RenderThresholdRows();

            _numDefaultThreshold = UiKit.Number(0m, 1_000_000m, 2, 100, 10m);
            _numDefaultThreshold.Enabled = canEdit;

            _chkOnlyZero = new CheckBox
            {
                Text = "Only when 0",
                AutoSize = true,
                Checked = false,
                Enabled = canEdit,
                ForeColor = Theme.Muted,
                BackColor = Theme.Card,
                Font = Theme.Font(9f),
                Margin = new Padding(0, 6, 12, 0)
            };

            _btnApplyDefault = UiKit.Button("Apply to All", ButtonKind.Secondary, 110, OnApplyDefaultThresholdAsync);
            _btnApplyDefault.Enabled = canEdit;

            _btnSaveThresholds = UiKit.Button("Save Thresholds", ButtonKind.Primary, 130, OnSaveThresholdsAsync);
            _btnSaveThresholds.Enabled = canEdit;

            toolbar.Controls.Add(_txtThreshSearch);
            toolbar.Controls.Add(UiKit.FilterLabel("Default:", _numDefaultThreshold));
            toolbar.Controls.Add(_numDefaultThreshold);
            toolbar.Controls.Add(_chkOnlyZero);
            toolbar.Controls.Add(_btnApplyDefault);
            toolbar.Controls.Add(_btnSaveThresholds);

            _threshGrid = UiKit.Grid();
            _threshGrid.ReadOnly = !canEdit;
            _threshGrid.EditMode = canEdit ? DataGridViewEditMode.EditOnEnter : DataGridViewEditMode.EditProgrammatically;
            _threshGrid.DataError += (_, ev) => ev.ThrowException = false;
            _threshGrid.EditingControlShowing += OnThreshGridEditingControlShowing;
            _threshGrid.CellEndEdit += OnThreshGridCellEndEdit;

            _threshGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ProductId",
                Visible = false,
                ReadOnly = true
            });
            _threshGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ProductCode",
                HeaderText = "Code",
                FillWeight = 16,
                ReadOnly = true
            });
            _threshGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ProductName",
                HeaderText = "Product",
                FillWeight = 34,
                ReadOnly = true
            });
            _threshGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "QuantityOnHand",
                HeaderText = "On Hand",
                FillWeight = 14,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            _threshGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ReorderLevel",
                HeaderText = canEdit ? "Low Stock Threshold (Edit)" : "Low Stock Threshold",
                FillWeight = 20,
                ReadOnly = !canEdit,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = DataGridViewContentAlignment.MiddleRight,
                    BackColor = canEdit ? Theme.Input : Theme.Card,
                    ForeColor = canEdit ? Theme.Gold : Theme.Text
                }
            });
            _threshGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Status",
                HeaderText = "Stock Status",
                FillWeight = 16,
                ReadOnly = true
            });
            UiKit.ColorStatusColumn(_threshGrid, "Status");

            body.Controls.Add(_threshGrid);
            body.Controls.Add(toolbar);
            body.Controls.Add(_lblThreshScope);
            return section;
        }

        private string GetScopeBannerText()
        {
            string scope = Session.ActiveBranchId.HasValue
                ? $"Branch Scope: {Session.ActiveBranchName ?? $"Branch #{Session.ActiveBranchId.Value}"}"
                : "Global Scope: All Branches (Consolidated)";
            string perm = Session.IsAdminOrAbove ? "Editable (Administrator)" : "Read-only (Administrator required to change)";
            return $"{scope}   •   {perm}";
        }

        private void LoadThresholdState(
            List<global::Polarity.domain.entities.Product> products,
            List<global::Polarity.domain.entities.Inventory> inventories,
            decimal defaultThreshold)
        {
            _lblThreshScope.Text = GetScopeBannerText();
            var invMap = inventories.ToDictionary(i => i.ProductId);

            _thresholdRows.Clear();
            foreach (var p in products.Where(p => p.IsActive).OrderBy(p => p.ProductCode))
            {
                invMap.TryGetValue(p.ProductId, out var inv);
                decimal level = inv?.ReorderLevel ?? 0m;
                _thresholdRows.Add(new ThresholdRowState
                {
                    ProductId = p.ProductId,
                    ProductCode = p.ProductCode,
                    ProductName = p.ProductName,
                    QuantityOnHand = inv?.QuantityOnHand ?? 0m,
                    OriginalReorderLevel = level,
                    CurrentReorderLevel = level
                });
            }

            decimal clampedDefault = Math.Clamp(decimal.Round(defaultThreshold, 2), _numDefaultThreshold.Minimum, _numDefaultThreshold.Maximum);
            _loadedDefaultThreshold = clampedDefault;
            _numDefaultThreshold.Value = clampedDefault;

            RenderThresholdRows();
        }

        private void RenderThresholdRows()
        {
            if (_threshGrid == null) return;
            string q = (_txtThreshSearch?.Text ?? string.Empty).Trim();

            var filtered = string.IsNullOrWhiteSpace(q)
                ? _thresholdRows
                : _thresholdRows.Where(r =>
                    r.ProductCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.ProductName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

            _threshGrid.Rows.Clear();
            foreach (var item in filtered)
            {
                string status = ComputeStockStatus(item.QuantityOnHand, item.CurrentReorderLevel);
                _threshGrid.Rows.Add(
                    item.ProductId,
                    item.ProductCode,
                    item.ProductName,
                    item.QuantityOnHand.ToString("N2"),
                    item.CurrentReorderLevel.ToString("0.##"),
                    status);
            }
        }

        private static string ComputeStockStatus(decimal qtyOnHand, decimal reorderLevel)
        {
            if (qtyOnHand <= 0m) return "Out of Stock";
            if (reorderLevel > 0m && qtyOnHand <= reorderLevel) return "Low Stock";
            return "In Stock";
        }

        private void OnThreshGridEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (_threshGrid.CurrentCell?.OwningColumn?.Name != "ReorderLevel") return;
            if (e.Control is TextBox tb)
            {
                tb.KeyPress -= ThresholdNumericKeyPress;
                tb.KeyPress += ThresholdNumericKeyPress;
            }
        }

        private static void ThresholdNumericKeyPress(object? sender, KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
            if (e.KeyChar == '.' && sender is TextBox tb && !tb.Text.Contains('.')) return;
            e.Handled = true;
        }

        private void OnThreshGridCellEndEdit(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_threshGrid.Columns[e.ColumnIndex].Name != "ReorderLevel") return;

            var row = _threshGrid.Rows[e.RowIndex];
            if (row.Cells["ProductId"].Value == null) return;
            int productId = Convert.ToInt32(row.Cells["ProductId"].Value);
            var state = _thresholdRows.FirstOrDefault(r => r.ProductId == productId);
            if (state == null) return;

            string raw = (row.Cells["ReorderLevel"].Value?.ToString() ?? string.Empty).Replace(",", "").Trim();
            if (!decimal.TryParse(raw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal parsed)
                && !decimal.TryParse(raw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out parsed))
            {
                Dialogs.Warn(this, "Low stock threshold must be a valid number (0 or greater).");
                row.Cells["ReorderLevel"].Value = state.CurrentReorderLevel.ToString("0.##");
                return;
            }

            if (parsed < 0m || parsed > 1_000_000m)
            {
                Dialogs.Warn(this, "Low stock threshold must be between 0 and 1,000,000.");
                row.Cells["ReorderLevel"].Value = state.CurrentReorderLevel.ToString("0.##");
                return;
            }

            state.CurrentReorderLevel = decimal.Round(parsed, 2);
            row.Cells["ReorderLevel"].Value = state.CurrentReorderLevel.ToString("0.##");
            row.Cells["Status"].Value = ComputeStockStatus(state.QuantityOnHand, state.CurrentReorderLevel);
        }

        private async void OnApplyDefaultThresholdAsync(object? sender, EventArgs e)
        {
            if (!Session.IsAdminOrAbove)
            {
                Dialogs.Warn(this, "Only administrators can modify low stock thresholds.");
                return;
            }
            if (!UiKit.TryCommitNumber(_numDefaultThreshold, "Default Threshold", out decimal defaultVal, this))
                return;

            string targetScope = Session.ActiveBranchId.HasValue
                ? (Session.ActiveBranchName ?? $"Branch #{Session.ActiveBranchId.Value}")
                : "All Branches (Global)";
            string modeNote = _chkOnlyZero.Checked
                ? "only to products whose threshold is currently 0"
                : "to ALL active products";

            if (!Dialogs.Confirm(
                this,
                $"Apply a low stock threshold of {defaultVal:0.##} {modeNote} for {targetScope}?",
                "Confirm Bulk Threshold Update"))
                return;

            _btnApplyDefault.Enabled = false;
            _btnSaveThresholds.Enabled = false;
            try
            {
                var req = new global::Polarity.domain.contracts.BulkThresholdUpdateRequest
                {
                    BranchId = Session.ActiveBranchId,
                    ApplyToAllValue = decimal.Round(defaultVal, 2),
                    OnlyWhenZero = _chkOnlyZero.Checked
                };
                await _invApi.SaveThresholdsAsync(req, Session.ActiveBranchId);
                _loadedDefaultThreshold = decimal.Round(defaultVal, 2);
                Dialogs.Info(this, $"Updated low stock thresholds to {defaultVal:0.##} ({modeNote}).", "Thresholds Updated");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not update default thresholds.", ex);
            }
            finally
            {
                _btnApplyDefault.Enabled = Session.IsAdminOrAbove;
                _btnSaveThresholds.Enabled = Session.IsAdminOrAbove;
            }
        }

        private async void OnSaveThresholdsAsync(object? sender, EventArgs e)
        {
            if (!Session.IsAdminOrAbove)
            {
                Dialogs.Warn(this, "Only administrators can modify low stock thresholds.");
                return;
            }

            if (_threshGrid.IsCurrentCellInEditMode)
                _threshGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            _threshGrid.EndEdit();

            var changed = _thresholdRows
                .Where(r => r.CurrentReorderLevel != r.OriginalReorderLevel)
                .Select(r => new global::Polarity.domain.contracts.ProductThresholdItemDto
                {
                    ProductId = r.ProductId,
                    ReorderLevel = r.CurrentReorderLevel
                })
                .ToList();

            if (changed.Count == 0)
            {
                if (!UiKit.TryCommitNumber(_numDefaultThreshold, "Default Threshold", out decimal editedDefault, this))
                    return;
                if (editedDefault != _loadedDefaultThreshold)
                {
                    OnApplyDefaultThresholdAsync(sender, e);
                    return;
                }
                Dialogs.Info(this, "No low stock threshold changes detected.", "Up to Date");
                return;
            }

            _btnApplyDefault.Enabled = false;
            _btnSaveThresholds.Enabled = false;
            try
            {
                var req = new global::Polarity.domain.contracts.BulkThresholdUpdateRequest
                {
                    BranchId = Session.ActiveBranchId,
                    Items = changed
                };
                await _invApi.SaveThresholdsAsync(req, Session.ActiveBranchId);
                Dialogs.Info(this, $"Saved low stock threshold changes for {changed.Count} product(s).", "Thresholds Saved");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not save threshold changes.", ex);
            }
            finally
            {
                _btnApplyDefault.Enabled = Session.IsAdminOrAbove;
                _btnSaveThresholds.Enabled = Session.IsAdminOrAbove;
            }
        }

        private sealed class ThresholdRowState
        {
            public int ProductId { get; init; }
            public string ProductCode { get; init; } = string.Empty;
            public string ProductName { get; init; } = string.Empty;
            public decimal QuantityOnHand { get; init; }
            public decimal OriginalReorderLevel { get; set; }
            public decimal CurrentReorderLevel { get; set; }
        }

        private static string BuildSystemInfoText(TenantSubscriptionOverviewDto? overview)
        {
            string orgLine = overview != null
                ? $"{overview.CompanyName} ({overview.CompanyCode}) — Company #{Session.CompanyId}"
                : $"{Session.Current.CompanyName ?? "Tenant Organization"} — Company #{Session.CompanyId}";

            string modLine = overview != null && overview.EnabledModules.Count > 0
                ? string.Join(", ", overview.EnabledModules.Select(FormatModuleName))
                : string.Join(", ", (Session.Current.EnabledModules ?? Array.Empty<string>()).Select(FormatModuleName));

            return
                $"Organization:       {orgLine}\n" +
                $"Application:        Polarity IT Trading ERP\n" +
                $"Signed-In User:     {Session.Current.FullName} ({Session.Current.Email})\n" +
                $"Assigned Role:      {Session.PrimaryRole}\n" +
                $"API Endpoint:       {ApiClientBase.ApiBaseUrl}\n" +
                $"Currency / Auth:    {Theme.Currency} (PHP)  •  ASP.NET Core Identity + JWT Bearer\n" +
                $"Active Modules:     {modLine}";
        }

        internal static string FormatModuleName(string key) => (key ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "dashboard" => "Dashboard",
            "pos" => "POS",
            "sales" => "Sales",
            "customers" => "Customers",
            "inventory" => "Inventory",
            "procurement" => "Procurement",
            "suppliers" => "Suppliers",
            "deliveries" => "Deliveries",
            "finance" => "Finance & Tax",
            "payroll" => "Payroll",
            "employees" => "Employees",
            "departments" => "Departments",
            "leave_attendance" => "Leave & Attendance",
            "my_attendance" => "My Time Attendance",
            "users" => "User Management",
            "branches" => "Branch Management",
            "reports" => "Reports",
            "backup" => "Cloud Backup",
            "settings" => "Settings",
            _ => key ?? string.Empty
        };
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class UpgradeSubscriptionDialog : DialogBase
    {
        private readonly OperationsApiService _opsApi;
        private readonly PlanUpgradeOptionDto _target;
        private readonly ComboBox _cboBillingCycle;
        private readonly Label _lblRateSummary;
        private readonly TextBox _txtReference;
        private readonly TextBox _txtNotes;
        private readonly Button _btnConfirm;

        public UpgradeSubscriptionResultDto? Result { get; private set; }

        public UpgradeSubscriptionDialog(
            OperationsApiService opsApi,
            TenantSubscriptionOverviewDto current,
            PlanUpgradeOptionDto target)
            : base($"Upgrade to {target.PlanName}", 560, 480)
        {
            _opsApi = opsApi;
            _target = target;

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Navy
            };

            var lblPath = UiKit.Label(
                $"{current.CurrentPlan}  →  {target.PlanName}",
                12.5f,
                Theme.Text,
                true);
            lblPath.UseMnemonic = false;
            lblPath.Margin = new Padding(0, 4, 0, 8);

            string unlocked = target.NewlyUnlockedModules.Count > 0
                ? string.Join(", ", target.NewlyUnlockedModules.Select(SettingsPage.FormatModuleName))
                : "Higher seat limit (" + target.DefaultMaxUsers + " users)";

            var lblDetails = new Label
            {
                Width = 495,
                Height = 62,
                Font = Theme.Font(9.5f),
                ForeColor = Theme.Muted,
                BackColor = Theme.Navy,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, 10),
                Text = $"Monthly Rate: {Theme.Money(target.MonthlyPrice)}/mo  •  Seat Limit: {target.DefaultMaxUsers} users\n" +
                       $"Unlocks: {unlocked}"
            };

            _cboBillingCycle = UiKit.Combo(495);
            _cboBillingCycle.Items.AddRange(new object[] { "Monthly", "Annual" });
            int idx = current.BillingCycle.Equals("Annual", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _cboBillingCycle.SelectedIndex = idx;

            _lblRateSummary = new Label
            {
                Width = 495,
                Height = 26,
                Font = Theme.Font(9.5f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.Navy,
                UseMnemonic = false,
                Margin = new Padding(0, 2, 0, 10)
            };
            UpdateRateSummary();
            _cboBillingCycle.SelectedIndexChanged += (_, _) => UpdateRateSummary();

            _txtReference = UiKit.TextBox("Optional payment or billing reference", 495);
            _txtNotes = UiKit.TextBox("Optional upgrade reason or notes", 495);

            flow.Controls.Add(lblPath);
            flow.Controls.Add(lblDetails);
            flow.Controls.Add(UiKit.Field("Billing Cycle", _cboBillingCycle, 495));
            flow.Controls.Add(_lblRateSummary);
            flow.Controls.Add(UiKit.Field("Payment Reference (Optional)", _txtReference, 495));
            flow.Controls.Add(UiKit.Field("Notes (Optional)", _txtNotes, 495));

            Body.Controls.Add(flow);

            _btnConfirm = AddFooterButton("Confirm Upgrade", ButtonKind.Primary, OnConfirmAsync, 160);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }, 105);
        }

        private void UpdateRateSummary()
        {
            string cycle = _cboBillingCycle.SelectedItem?.ToString() ?? "Monthly";
            if (cycle.Equals("Annual", StringComparison.OrdinalIgnoreCase))
            {
                DateTime renew = DateTime.Now.AddYears(1);
                _lblRateSummary.Text = $"Annual Total: {Theme.Money(_target.MonthlyPrice * 12m)} / year   •   Next Renewal: {renew:MMM dd, yyyy}";
            }
            else
            {
                DateTime renew = DateTime.Now.AddMonths(1);
                _lblRateSummary.Text = $"Monthly Rate: {Theme.Money(_target.MonthlyPrice)} / month   •   Next Renewal: {renew:MMM dd, yyyy}";
            }
        }

        private async void OnConfirmAsync(object? sender, EventArgs e)
        {
            _btnConfirm.Enabled = false;
            string originalText = _btnConfirm.Text;
            _btnConfirm.Text = "Upgrading...";
            try
            {
                string cycle = _cboBillingCycle.SelectedItem?.ToString() ?? "Monthly";
                var req = new UpgradeSubscriptionRequest
                {
                    TargetPlan = _target.PlanName,
                    BillingCycle = cycle,
                    PaymentReference = string.IsNullOrWhiteSpace(_txtReference.Text) ? null : _txtReference.Text.Trim(),
                    Notes = string.IsNullOrWhiteSpace(_txtNotes.Text) ? null : _txtNotes.Text.Trim()
                };

                Result = await _opsApi.UpgradeTenantSubscriptionAsync(req);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not upgrade subscription.", ex);
                _btnConfirm.Text = originalText;
                _btnConfirm.Enabled = true;
            }
        }
    }
}
