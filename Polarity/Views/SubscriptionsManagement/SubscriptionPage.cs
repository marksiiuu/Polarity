using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Dedicated Subscription Plan module displaying plan switches (upgrades, moving back to other
    /// tiers, reactivation, cancellation) and per-module monthly add-on pricing.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class SubscriptionPage : PageBase
    {
        private readonly OperationsApiService _opsApi = new();
        private readonly Func<string[], string?, Task>? _onSubscriptionChanged;

        private readonly Label _lblPlanVal, _lblPlanCap;
        private readonly Label _lblPriceVal, _lblPriceCap;
        private readonly Label _lblSeatsVal, _lblSeatsCap;
        private readonly Label _lblModVal, _lblModCap;

        private readonly Button _btnCancelPlan;
        private readonly Label _lblUpgradeBanner;
        private readonly TableLayoutPanel _planCardsGrid;
        private readonly Label _lblBasisBanner;
        private readonly DataGridView _moduleGrid;

        private TenantSubscriptionOverviewDto? _overview;

        public SubscriptionPage(Func<string[], string?, Task>? onSubscriptionChanged = null)
            : base("Subscription Plan", "Manage plan upgrades, switching plans, cancellation, and per-module add-ons.")
        {
            _onSubscriptionChanged = onSubscriptionChanged;

            _btnCancelPlan = UiKit.Button("Cancel Current Plan", ButtonKind.Danger, 175, OnCancelPlanClickAsync);
            AddActions(
                _btnCancelPlan,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync()));

            SetCards(
                UiKit.SummaryCard("Current Plan", out _lblPlanVal, out _lblPlanCap, Theme.Gold),
                UiKit.SummaryCard("Monthly Rate", out _lblPriceVal, out _lblPriceCap, Theme.Info),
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
                RowCount = 2,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 1. Plan Tiers & Switch Plans Section
            var plansSection = UiKit.Section(
                "Subscription Tiers & Plan Switching",
                "Upgrade to unlock bundled modules, move back to a smaller tier, reactivate a cancelled plan, or cancel your current plan.",
                out var plansBody);
            plansSection.Dock = DockStyle.Top;
            plansSection.Height = 435;
            plansSection.Margin = new Padding(0, 0, 0, 14);

            _lblUpgradeBanner = new Label
            {
                Dock = DockStyle.Top,
                Height = 36,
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

            // 2. Per-Module Plan & Optional Add-On Breakdown
            var breakdownSection = UiKit.Section(
                "Module Plan & Add-On Breakdown",
                "Compare each module's included plan tier, activation status, and individual monthly add-on rate.",
                out var breakdownBody);
            breakdownSection.Dock = DockStyle.Top;
            breakdownSection.Height = 560;
            breakdownSection.Margin = new Padding(0, 0, 0, 12);

            _lblBasisBanner = new Label
            {
                Dock = DockStyle.Top,
                Height = 34,
                Font = Theme.Font(9f, FontStyle.Bold),
                ForeColor = Theme.Info,
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 0, 12, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Text = "Loading bundle pricing summary..."
            };

            _moduleGrid = UiKit.Grid();
            _moduleGrid.Columns.Add("ModuleName", "Module");
            _moduleGrid.Columns.Add("Category", "Category");
            _moduleGrid.Columns.Add("IncludedInPlan", "Plan Tier");
            _moduleGrid.Columns.Add("AddOnCost", "Add-On Rate");
            _moduleGrid.Columns.Add("Status", "Status");

            _moduleGrid.Columns["ModuleName"]!.FillWeight = 28;
            _moduleGrid.Columns["Category"]!.FillWeight = 16;
            _moduleGrid.Columns["IncludedInPlan"]!.FillWeight = 18;
            _moduleGrid.Columns["AddOnCost"]!.FillWeight = 19;
            _moduleGrid.Columns["Status"]!.FillWeight = 19;

            _moduleGrid.Columns["AddOnCost"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            UiKit.ColorStatusColumn(_moduleGrid, "Status");
            _moduleGrid.Columns.Add(UiKit.GridButton("Action", "Action", 125));
            _moduleGrid.CellContentClick += OnModuleGridClick;

            breakdownBody.Controls.Add(_moduleGrid);
            breakdownBody.Controls.Add(_lblBasisBanner);

            stack.Controls.Add(plansSection, 0, 0);
            stack.Controls.Add(breakdownSection, 0, 1);
            scrollHost.Controls.Add(stack);

            SetContent(scrollHost);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading subscription plan and module cost breakdown...");
            try
            {
                _overview = await _opsApi.GetTenantSubscriptionAsync();
                RenderOverview(_overview);
                HideState();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load subscription details: " + ex.Message, LoadAsync);
            }
        }

        private void RenderOverview(TenantSubscriptionOverviewDto overview)
        {
            bool isCancelled = overview.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase);
            bool isSuspended = overview.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase);
            bool canModify = !isCancelled && !isSuspended;

            _btnCancelPlan.Visible = canModify;

            _lblPlanVal.Text = overview.CurrentPlan;
            _lblPlanCap.Text = isCancelled
                ? $"Cancelled • Previous {overview.CurrentPlan}"
                : $"{overview.Status} • {overview.BillingCycle} billing";

            decimal displayAnnual = overview.MonthlyPrice * 12m;
            _lblPriceVal.Text = Theme.Money(overview.MonthlyPrice) + "/mo";
            _lblPriceCap.Text = isCancelled
                ? "Billing paused (Cancelled)"
                : overview.AddOnModulesPrice > 0m
                    ? $"Base {Theme.Money(overview.BasePlanPrice)} + Add-Ons {Theme.Money(overview.AddOnModulesPrice)}"
                    : (overview.BillingCycle.Equals("Annual", StringComparison.OrdinalIgnoreCase)
                        ? $"{Theme.Money(displayAnnual)}/yr • Renews {overview.RenewalDate.ToLocalTime():MMM dd, yyyy}"
                        : $"Renews {overview.RenewalDate.ToLocalTime():MMM dd, yyyy}");

            int remainingSeats = Math.Max(0, overview.MaxUsers - overview.ActiveUsers);
            _lblSeatsVal.Text = $"{overview.ActiveUsers} / {overview.MaxUsers}";
            _lblSeatsCap.Text = isCancelled
                ? "Operational access paused"
                : $"{remainingSeats} user seat(s) remaining";

            int coreCount = overview.ModuleBreakdown.Count(m => m.IsCore && m.IsEnabled);
            int optCount = overview.ModuleBreakdown.Count(m => !m.IsCore && m.IsEnabled);
            _lblModVal.Text = $"{overview.EnabledModules.Count} / {ErpModules.AllModules.Length}";
            _lblModCap.Text = isCancelled
                ? "Subscription Plan only (Paused)"
                : $"{coreCount} Core + {optCount} Optional active";

            if (isSuspended)
            {
                _lblUpgradeBanner.ForeColor = Theme.Danger;
                _lblUpgradeBanner.Text = "Subscription status is Suspended. Plan changes and add-ons are disabled until reactivated by Platform Support.";
            }
            else if (isCancelled)
            {
                _lblUpgradeBanner.ForeColor = Theme.Danger;
                _lblUpgradeBanner.Text = "Your subscription is cancelled. Operational modules are paused. Select any plan below to reactivate your account.";
            }
            else if (overview.IsTopPlan)
            {
                _lblUpgradeBanner.ForeColor = Theme.Success;
                _lblUpgradeBanner.Text = $"You are on the top tier ({SubscriptionPlans.MediumEnterprise}). All {ErpModules.AllModules.Length} modules are active, or you can switch back to a smaller plan below.";
            }
            else
            {
                var nextPlan = overview.Plans.FirstOrDefault(p => p.CanUpgradeTo);
                _lblUpgradeBanner.ForeColor = Theme.Gold;
                _lblUpgradeBanner.Text = nextPlan != null
                    ? $"Upgrade to {nextPlan.PlanName} ({Theme.Money(nextPlan.MonthlyPrice)}/mo), switch back to a lower plan, or add optional modules below."
                    : "Switch between plans or add individual optional modules below.";
            }

            _planCardsGrid.SuspendLayout();
            var oldCards = _planCardsGrid.Controls.Cast<Control>().ToList();
            _planCardsGrid.Controls.Clear();
            foreach (var old in oldCards) old.Dispose();

            for (int i = 0; i < overview.Plans.Count && i < 3; i++)
            {
                var card = BuildPlanCard(overview, overview.Plans[i], !isSuspended, isCancelled, i == 2);
                _planCardsGrid.Controls.Add(card, i, 0);
            }
            _planCardsGrid.ResumeLayout();

            RenderModuleBreakdown(overview, canModify);
        }

        private void RenderModuleBreakdown(TenantSubscriptionOverviewDto overview, bool canModify)
        {
            decimal smallAddOnSum = overview.ModuleBreakdown
                .Where(m => m.IncludedInPlan.Equals(SubscriptionPlans.SmallEnterprise, StringComparison.OrdinalIgnoreCase))
                .Sum(m => m.MonthlyAddOnPrice);
            decimal smallBundleDelta = SubscriptionPlans.GetMonthlyPrice(SubscriptionPlans.SmallEnterprise)
                - SubscriptionPlans.GetMonthlyPrice(SubscriptionPlans.MicroEnterprise);
            decimal smallSavings = Math.Max(0m, smallAddOnSum - smallBundleDelta);

            decimal mediumAddOnSum = overview.ModuleBreakdown
                .Where(m => m.IncludedInPlan.Equals(SubscriptionPlans.MediumEnterprise, StringComparison.OrdinalIgnoreCase))
                .Sum(m => m.MonthlyAddOnPrice);
            decimal mediumPrice = SubscriptionPlans.GetMonthlyPrice(SubscriptionPlans.MediumEnterprise);

            _lblBasisBanner.Text = overview.CurrentPlan.Equals(SubscriptionPlans.MediumEnterprise, StringComparison.OrdinalIgnoreCase)
                ? $"Full Suite Active: All {ErpModules.AllModules.Length} modules are included under {SubscriptionPlans.MediumEnterprise} at {Theme.Money(overview.MonthlyPrice)}/mo."
                : overview.CurrentPlan.Equals(SubscriptionPlans.SmallEnterprise, StringComparison.OrdinalIgnoreCase)
                    ? $"Upgrade Value: {SubscriptionPlans.MediumEnterprise} ({Theme.Money(mediumPrice)}/mo) bundles Branch Management (+{Theme.Money(mediumAddOnSum)}/mo add-on) and expands seats to {SubscriptionPlans.GetDefaultMaxUsers(SubscriptionPlans.MediumEnterprise)} users."
                    : $"Bundle Value: {SubscriptionPlans.SmallEnterprise} (+{Theme.Money(smallBundleDelta)}/mo) bundles 5 optional modules, saving {Theme.Money(smallSavings)}/mo vs individual add-ons ({Theme.Money(smallAddOnSum)}/mo).";

            _moduleGrid.Rows.Clear();
            foreach (var m in overview.ModuleBreakdown)
            {
                string addOnText = m.IsCore || m.IsIncludedInCurrentPlan
                    ? "₱0.00 (Included)"
                    : $"+{Theme.Money(m.MonthlyAddOnPrice)}/mo";

                string statusText = m.IsCore
                    ? "Active"
                    : m.IsIncludedInCurrentPlan
                        ? "Active"
                        : m.IsEnabled
                            ? "Add-On Active"
                            : "Available";

                string actionText = m.CanAddOptionalModule && canModify
                    ? "Add Module"
                    : m.IsEnabled
                        ? "Included"
                        : "Unavailable";

                int idx = _moduleGrid.Rows.Add(
                    m.ModuleName,
                    m.Category,
                    m.IncludedInPlan,
                    addOnText,
                    statusText,
                    actionText);
                _moduleGrid.Rows[idx].Tag = m;
            }
        }

        private Panel BuildPlanCard(
            TenantSubscriptionOverviewDto overview,
            PlanUpgradeOptionDto plan,
            bool accountNotSuspended,
            bool isCancelled,
            bool isLastColumn)
        {
            Color accent = plan.IsCurrentPlan
                ? Theme.Success
                : (isCancelled || plan.CanUpgradeTo)
                    ? Theme.Gold
                    : Theme.Info;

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
                : isCancelled
                    ? "REACTIVATE"
                    : plan.CanUpgradeTo
                        ? "UPGRADE"
                        : "SWITCH PLAN";
            Color badgeColor = plan.IsCurrentPlan
                ? Theme.Success
                : (isCancelled || plan.CanUpgradeTo)
                    ? Theme.Gold
                    : Theme.Info;
            var lblBadge = new Label
            {
                Text = badgeText,
                Dock = DockStyle.Right,
                Width = 90,
                TextAlign = ContentAlignment.MiddleRight,
                Font = Theme.Font(8f, FontStyle.Bold),
                ForeColor = badgeColor,
                BackColor = Theme.CardAlt
            };
            topHeader.Controls.Add(lblName);
            topHeader.Controls.Add(lblBadge);

            decimal upgradeDelta = Math.Max(0m, plan.MonthlyPrice - overview.BasePlanPrice);
            decimal downgradeSavings = Math.Max(0m, overview.BasePlanPrice - plan.MonthlyPrice);
            string priceLine = !isCancelled && plan.CanUpgradeTo
                ? $"{Theme.Money(plan.MonthlyPrice)} / mo (+{Theme.Money(upgradeDelta)}/mo)  •  {plan.DefaultMaxUsers} users"
                : plan.IsDowngrade
                    ? $"{Theme.Money(plan.MonthlyPrice)} / mo (Save {Theme.Money(downgradeSavings)}/mo)  •  {plan.DefaultMaxUsers} users"
                    : $"{Theme.Money(plan.MonthlyPrice)} / mo  •  Up to {plan.DefaultMaxUsers} users";

            var lblPrice = new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Font = Theme.Font(10.5f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.CardAlt,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Text = priceLine
            };

            var lblDesc = new Label
            {
                Dock = DockStyle.Top,
                Height = 46,
                Font = Theme.Font(9f),
                ForeColor = Theme.Muted,
                BackColor = Theme.CardAlt,
                Padding = new Padding(0, 4, 0, 4),
                UseMnemonic = false,
                Text = plan.Description
            };

            string moduleSummary = plan.IsCurrentPlan
                ? "Active modules: " + string.Join(", ", overview.EnabledModules.Select(SettingsPage.FormatModuleName))
                : isCancelled
                    ? (plan.NewlyUnlockedModules.Count > 0
                        ? $"Restores {plan.DefaultMaxUsers} seats + modules: " + string.Join(", ", plan.NewlyUnlockedModules.Select(SettingsPage.FormatModuleName))
                        : $"Restores all {ErpModules.CoreModules.Length} Core modules and {plan.DefaultMaxUsers} user seats.")
                    : plan.CanUpgradeTo
                        ? (plan.NewlyUnlockedModules.Count > 0
                            ? "Newly unlocked: " + string.Join(", ", plan.NewlyUnlockedModules.Select(SettingsPage.FormatModuleName))
                            : "Includes higher user seat capacity (" + plan.DefaultMaxUsers + " users) and full tier entitlements.")
                        : (plan.RemovedModulesOnSwitch.Count > 0
                            ? $"Moves back to {plan.DefaultMaxUsers} seats. Deactivates: " + string.Join(", ", plan.RemovedModulesOnSwitch.Select(SettingsPage.FormatModuleName))
                            : $"Moves back to {plan.PlanName} ({plan.DefaultMaxUsers} user seats).");

            var lblModules = new Label
            {
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.8f),
                ForeColor = plan.IsCurrentPlan ? Theme.Muted : Theme.Text,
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

            string shortPlan = plan.PlanName.Replace(" Enterprise", "");
            if (isCancelled || plan.CanUpgradeTo)
            {
                string btnLabel = isCancelled ? $"Reactivate {shortPlan}" : $"Upgrade to {shortPlan}";
                var btnAction = UiKit.Button(btnLabel, ButtonKind.Primary, 0, async (_, _) =>
                    await OpenSwitchPlanDialogAsync(overview, plan, isCancelled));
                btnAction.Dock = DockStyle.Fill;
                btnAction.Margin = Padding.Empty;
                btnAction.Enabled = accountNotSuspended;
                footer.Controls.Add(btnAction);
            }
            else if (plan.IsCurrentPlan)
            {
                var btnCurrent = UiKit.Button("Current Plan", ButtonKind.Secondary, 0);
                btnCurrent.Dock = DockStyle.Fill;
                btnCurrent.Margin = Padding.Empty;
                btnCurrent.Enabled = false;
                footer.Controls.Add(btnCurrent);
            }
            else
            {
                var btnSwitch = UiKit.Button($"Switch to {shortPlan}", ButtonKind.Secondary, 0, async (_, _) =>
                    await OpenSwitchPlanDialogAsync(overview, plan, false));
                btnSwitch.Dock = DockStyle.Fill;
                btnSwitch.Margin = Padding.Empty;
                btnSwitch.Enabled = accountNotSuspended;
                footer.Controls.Add(btnSwitch);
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

        private async void OnModuleGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_moduleGrid.Columns[e.ColumnIndex].Name != "Action") return;
            if (_moduleGrid.Rows[e.RowIndex].Tag is not ModulePricingItemDto item || _overview == null) return;

            if (item.IsEnabled)
            {
                Dialogs.Info(
                    this,
                    item.IsCore
                        ? $"{item.ModuleName} is a Core module and is already included across all subscription plans."
                        : item.IsIncludedInCurrentPlan
                            ? $"{item.ModuleName} is already included in your {_overview.CurrentPlan} plan."
                            : $"{item.ModuleName} is already enabled as an active add-on ({Theme.Money(item.MonthlyAddOnPrice)}/mo).",
                    item.ModuleName);
                return;
            }

            if (!item.CanAddOptionalModule)
            {
                Dialogs.Warn(this, $"'{item.ModuleName}' cannot be added separately.");
                return;
            }

            if (_overview.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase) ||
                _overview.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
            {
                Dialogs.Warn(this, $"Your subscription is {_overview.Status}. Reactivate via Platform Support before adding modules.");
                return;
            }

            using var dlg = new AddOptionalModuleDialog(_opsApi, _overview, item);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.Result == null)
                return;

            if (_onSubscriptionChanged != null)
                await _onSubscriptionChanged(dlg.Result.EnabledModules.ToArray(), _overview.Status);

            Dialogs.Info(
                this,
                $"{item.ModuleName} is now active!\n\n" +
                $"Add-On Rate: +{Theme.Money(item.MonthlyAddOnPrice)}/mo\n" +
                $"New Monthly Total: {Theme.Money(dlg.Result.MonthlyPrice)}/mo",
                "Optional Module Enabled");

            await LoadAsync();
        }

        private async Task OpenSwitchPlanDialogAsync(TenantSubscriptionOverviewDto overview, PlanUpgradeOptionDto targetPlan, bool isReactivation)
        {
            using var dlg = new UpgradeSubscriptionDialog(_opsApi, overview, targetPlan, isReactivation);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.Result == null)
                return;

            var res = dlg.Result;
            if (_onSubscriptionChanged != null)
                await _onSubscriptionChanged(res.EnabledModules.ToArray(), res.Status);

            string title = isReactivation
                ? "Subscription Reactivated"
                : targetPlan.IsDowngrade
                    ? "Plan Switched"
                    : "Subscription Upgraded";

            string detailLine = isReactivation || !targetPlan.IsDowngrade
                ? $"Unlocked: {(res.NewlyUnlockedModules.Count > 0 ? string.Join(", ", res.NewlyUnlockedModules.Select(SettingsPage.FormatModuleName)) : $"Updated seat limit ({res.MaxUsers} users)")}"
                : $"Deactivated: {(res.DisabledModules.Count > 0 ? string.Join(", ", res.DisabledModules.Select(SettingsPage.FormatModuleName)) : "None (Core suite retained)")}";

            Dialogs.Info(
                this,
                $"{res.Message}\n\n" +
                $"New Rate: {Theme.Money(res.MonthlyPrice)}/mo ({res.BillingCycle})\n" +
                $"Seat Limit: {res.MaxUsers} users\n" +
                $"Next Renewal: {res.RenewalDate.ToLocalTime():MMM dd, yyyy}\n" +
                detailLine,
                title);

            await LoadAsync();
        }

        private async void OnCancelPlanClickAsync(object? sender, EventArgs e)
        {
            if (_overview == null) return;
            using var dlg = new CancelSubscriptionDialog(_opsApi, _overview);
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.Result == null)
                return;

            var res = dlg.Result;
            if (_onSubscriptionChanged != null)
                await _onSubscriptionChanged(res.EnabledModules.ToArray(), res.Status);

            Dialogs.Info(
                this,
                $"{res.Message}\n\nOperational ERP modules have been paused.\nYou can reactivate or select another plan directly on this Subscription Plan page anytime.",
                "Subscription Cancelled");

            await LoadAsync();
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class UpgradeSubscriptionDialog : DialogBase
    {
        private readonly OperationsApiService _opsApi;
        private readonly PlanUpgradeOptionDto _target;
        private readonly bool _isReactivation;
        private readonly ComboBox _cboBillingCycle;
        private readonly Label _lblRateSummary;
        private readonly TextBox _txtReference;
        private readonly TextBox _txtNotes;
        private readonly Button _btnConfirm;

        public UpgradeSubscriptionResultDto? Result { get; private set; }

        public UpgradeSubscriptionDialog(
            OperationsApiService opsApi,
            TenantSubscriptionOverviewDto current,
            PlanUpgradeOptionDto target,
            bool isReactivation = false)
            : base(
                isReactivation
                    ? $"Reactivate — {target.PlanName}"
                    : target.IsDowngrade
                        ? $"Move Back to {target.PlanName}"
                        : $"Upgrade to {target.PlanName}",
                570,
                500)
        {
            _opsApi = opsApi;
            _target = target;
            _isReactivation = isReactivation;

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Navy
            };

            string pathTitle = isReactivation
                ? $"Cancelled ({current.CurrentPlan})  ->  {target.PlanName}"
                : $"{current.CurrentPlan}  ->  {target.PlanName}";

            var lblPath = UiKit.Label(pathTitle, 12.5f, Theme.Text, true);
            lblPath.UseMnemonic = false;
            lblPath.Margin = new Padding(0, 4, 0, 8);

            string moduleNote = isReactivation
                ? (target.NewlyUnlockedModules.Count > 0
                    ? "Restores: " + string.Join(", ", target.NewlyUnlockedModules.Select(SettingsPage.FormatModuleName))
                    : $"Restores all {ErpModules.CoreModules.Length} Core modules")
                : target.IsDowngrade
                    ? (target.RemovedModulesOnSwitch.Count > 0
                        ? "Deactivates: " + string.Join(", ", target.RemovedModulesOnSwitch.Select(SettingsPage.FormatModuleName))
                        : $"Moves back to {target.PlanName}")
                    : (target.NewlyUnlockedModules.Count > 0
                        ? "Unlocks: " + string.Join(", ", target.NewlyUnlockedModules.Select(SettingsPage.FormatModuleName))
                        : "Higher seat limit (" + target.DefaultMaxUsers + " users)");

            string seatWarning = (target.IsDowngrade || isReactivation) && current.ActiveUsers > target.DefaultMaxUsers
                ? $"\nWarning: {current.ActiveUsers} active users exceed {target.DefaultMaxUsers} seats (deactivate {current.ActiveUsers - target.DefaultMaxUsers} user(s) first)."
                : string.Empty;

            var lblDetails = new Label
            {
                Width = 505,
                Height = string.IsNullOrEmpty(seatWarning) ? 68 : 88,
                Font = Theme.Font(9.5f),
                ForeColor = target.IsDowngrade ? Theme.Gold : Theme.Muted,
                BackColor = Theme.Navy,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, 10),
                Text = $"Monthly Rate: {Theme.Money(target.MonthlyPrice)}/mo  •  Seat Limit: {target.DefaultMaxUsers} users\n{moduleNote}{seatWarning}"
            };

            _cboBillingCycle = UiKit.Combo(505);
            _cboBillingCycle.Items.AddRange(new object[] { "Monthly", "Annual" });
            int idx = current.BillingCycle.Equals("Annual", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _cboBillingCycle.SelectedIndex = idx;

            _lblRateSummary = new Label
            {
                Width = 505,
                Height = 26,
                Font = Theme.Font(9.5f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.Navy,
                UseMnemonic = false,
                Margin = new Padding(0, 2, 0, 10)
            };
            UpdateRateSummary();
            _cboBillingCycle.SelectedIndexChanged += (_, _) => UpdateRateSummary();

            _txtReference = UiKit.TextBox("Optional payment or billing reference", 505);
            _txtNotes = UiKit.TextBox("Optional reason or notes for this plan change", 505);

            flow.Controls.Add(lblPath);
            flow.Controls.Add(lblDetails);
            flow.Controls.Add(UiKit.Field("Billing Cycle", _cboBillingCycle, 505));
            flow.Controls.Add(_lblRateSummary);
            flow.Controls.Add(UiKit.Field("Payment Reference (Optional)", _txtReference, 505));
            flow.Controls.Add(UiKit.Field("Notes (Optional)", _txtNotes, 505));

            Body.Controls.Add(flow);

            string btnText = isReactivation
                ? "Reactivate Plan"
                : target.IsDowngrade
                    ? "Confirm Switch"
                    : "Confirm Upgrade";
            _btnConfirm = AddFooterButton(btnText, ButtonKind.Primary, OnConfirmAsync, 165);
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
            _btnConfirm.Text = "Applying...";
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

                Result = await _opsApi.SwitchTenantSubscriptionAsync(req);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, _isReactivation ? "Could not reactivate subscription." : "Could not change subscription plan.", ex);
                _btnConfirm.Text = originalText;
                _btnConfirm.Enabled = true;
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class CancelSubscriptionDialog : DialogBase
    {
        private readonly OperationsApiService _opsApi;
        private readonly TextBox _txtReason;
        private readonly Button _btnConfirm;

        public CancelSubscriptionResultDto? Result { get; private set; }

        public CancelSubscriptionDialog(OperationsApiService opsApi, TenantSubscriptionOverviewDto current)
            : base("Cancel Current Subscription Plan", 540, 390)
        {
            _opsApi = opsApi;

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Navy
            };

            var lblTitle = UiKit.Label($"Cancel {current.CurrentPlan} Plan?", 13f, Theme.Danger, true);
            lblTitle.UseMnemonic = false;
            lblTitle.Margin = new Padding(0, 4, 0, 8);

            var lblWarn = new Label
            {
                Width = 480,
                Height = 84,
                Font = Theme.Font(9.5f),
                ForeColor = Theme.Muted,
                BackColor = Theme.Navy,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, 12),
                Text = $"Current Rate: {Theme.Money(current.MonthlyPrice)}/mo ({current.BillingCycle})  •  Active Users: {current.ActiveUsers}\n" +
                       "Cancelling pauses all operational ERP modules and user access until an Administrator selects and reactivates a plan.\n" +
                       "All company databases and historical records are preserved."
            };

            _txtReason = UiKit.TextBox("Enter reason for cancelling subscription (required)", 480);

            flow.Controls.Add(lblTitle);
            flow.Controls.Add(lblWarn);
            flow.Controls.Add(UiKit.Field("Cancellation Reason *", _txtReason, 480));

            Body.Controls.Add(flow);

            _btnConfirm = AddFooterButton("Confirm Cancellation", ButtonKind.Danger, OnConfirmAsync, 195);
            AddFooterButton("Keep Current Plan", ButtonKind.Secondary, (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }, 165);
        }

        private async void OnConfirmAsync(object? sender, EventArgs e)
        {
            string reason = _txtReason.Text.Trim();
            if (string.IsNullOrWhiteSpace(reason))
            {
                Dialogs.Warn(this, "Please enter a reason before cancelling your current plan.");
                _txtReason.Focus();
                return;
            }

            _btnConfirm.Enabled = false;
            string originalText = _btnConfirm.Text;
            _btnConfirm.Text = "Cancelling...";
            try
            {
                Result = await _opsApi.CancelTenantSubscriptionAsync(new CancelSubscriptionRequest { Reason = reason });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not cancel subscription.", ex);
                _btnConfirm.Text = originalText;
                _btnConfirm.Enabled = true;
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class AddOptionalModuleDialog : DialogBase
    {
        private readonly OperationsApiService _opsApi;
        private readonly ModulePricingItemDto _module;
        private readonly TextBox _txtReference;
        private readonly TextBox _txtNotes;
        private readonly Button _btnConfirm;

        public UpgradeSubscriptionResultDto? Result { get; private set; }

        public AddOptionalModuleDialog(
            OperationsApiService opsApi,
            TenantSubscriptionOverviewDto current,
            ModulePricingItemDto module)
            : base($"Add Optional Module — {module.ModuleName}", 560, 440)
        {
            _opsApi = opsApi;
            _module = module;

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Navy
            };

            var lblTitle = UiKit.Label($"{module.ModuleName} ({module.IncludedInPlan} Module)", 12f, Theme.Text, true);
            lblTitle.UseMnemonic = false;
            lblTitle.Margin = new Padding(0, 4, 0, 8);

            decimal projectedMonthly = current.MonthlyPrice + module.MonthlyAddOnPrice;
            var lblSummary = new Label
            {
                Width = 495,
                Height = 90,
                Font = Theme.Font(9.5f),
                ForeColor = Theme.Muted,
                BackColor = Theme.Navy,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, 10),
                Text = $"Category: {module.Category}\n" +
                       $"Monthly Add-On Cost: +{Theme.Money(module.MonthlyAddOnPrice)} / month\n" +
                       $"Current Rate: {Theme.Money(current.MonthlyPrice)}/mo  ->  New Rate: {Theme.Money(projectedMonthly)}/mo\n" +
                       $"Tip: Upgrading your tier bundles multiple modules at a discount."
            };

            _txtReference = UiKit.TextBox("Optional payment or billing reference", 495);
            _txtNotes = UiKit.TextBox("Optional business justification or notes", 495);

            flow.Controls.Add(lblTitle);
            flow.Controls.Add(lblSummary);
            flow.Controls.Add(UiKit.Field("Payment Reference (Optional)", _txtReference, 495));
            flow.Controls.Add(UiKit.Field("Notes (Optional)", _txtNotes, 495));

            Body.Controls.Add(flow);

            _btnConfirm = AddFooterButton("Confirm Add-On", ButtonKind.Primary, OnConfirmAsync, 160);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }, 105);
        }

        private async void OnConfirmAsync(object? sender, EventArgs e)
        {
            _btnConfirm.Enabled = false;
            string originalText = _btnConfirm.Text;
            _btnConfirm.Text = "Activating...";
            try
            {
                Result = await _opsApi.AddOptionalModuleAsync(new AddOptionalModuleRequest
                {
                    ModuleKey = _module.ModuleKey,
                    PaymentReference = string.IsNullOrWhiteSpace(_txtReference.Text) ? null : _txtReference.Text.Trim(),
                    Notes = string.IsNullOrWhiteSpace(_txtNotes.Text) ? null : _txtNotes.Text.Trim()
                });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not add optional module.", ex);
                _btnConfirm.Text = originalText;
                _btnConfirm.Enabled = true;
            }
        }
    }
}

