namespace Polarity
{
    partial class SubscriptionsManagementForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            DataGridViewCellStyle headerStyle = new DataGridViewCellStyle();
            DataGridViewCellStyle cellStyle = new DataGridViewCellStyle();
            pnlSidebar = new Panel();
            lblLogo = new Label();
            lblPortal = new Label();
            btnNavActive = new Button();
            pnlTopbar = new Panel();
            lblContext = new Label();
            btnLogout = new Button();
            pnlHeader = new Panel();
            lblTitle = new Label();
            lblSubtitle = new Label();
            btnPrimary = new Button();
            btnRefresh = new Button();
            pnlCards = new Panel();
            pnlCard1 = new Panel();
            pnlAccent1 = new Panel();
            lblCardTitle1 = new Label();
            lblCardValue1 = new Label();
            pnlCard2 = new Panel();
            pnlAccent2 = new Panel();
            lblCardTitle2 = new Label();
            lblCardValue2 = new Label();
            pnlCard3 = new Panel();
            pnlAccent3 = new Panel();
            lblCardTitle3 = new Label();
            lblCardValue3 = new Label();
            pnlCard4 = new Panel();
            pnlAccent4 = new Panel();
            lblCardTitle4 = new Label();
            lblCardValue4 = new Label();
            pnlToolbar = new Panel();
            txtSearch = new TextBox();
            cboFilter = new ComboBox();
            pnlContent = new Panel();
            dgvMain = new DataGridView();
            colCompanyName = new DataGridViewTextBoxColumn();
            colPlanName = new DataGridViewTextBoxColumn();
            colBillingCycle = new DataGridViewTextBoxColumn();
            colMonthlyPrice = new DataGridViewTextBoxColumn();
            colRenewalDate = new DataGridViewTextBoxColumn();
            colStatus = new DataGridViewTextBoxColumn();
            pnlSidebar.SuspendLayout();
            pnlTopbar.SuspendLayout();
            pnlHeader.SuspendLayout();
            pnlCards.SuspendLayout();
            pnlCard1.SuspendLayout();
            pnlCard2.SuspendLayout();
            pnlCard3.SuspendLayout();
            pnlCard4.SuspendLayout();
            pnlToolbar.SuspendLayout();
            pnlContent.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)dgvMain).BeginInit();
            SuspendLayout();
            // 
            // pnlSidebar
            // 
            pnlSidebar.BackColor = Color.FromArgb(11, 25, 45);
            pnlSidebar.Controls.Add(btnNavActive);
            pnlSidebar.Controls.Add(lblPortal);
            pnlSidebar.Controls.Add(lblLogo);
            pnlSidebar.Dock = DockStyle.Left;
            pnlSidebar.Location = new Point(0, 0);
            pnlSidebar.Name = "pnlSidebar";
            pnlSidebar.Size = new Size(240, 760);
            pnlSidebar.TabIndex = 0;
            // 
            // lblLogo
            // 
            lblLogo.AutoSize = true;
            lblLogo.Font = new Font("Segoe UI", 16F, FontStyle.Bold);
            lblLogo.ForeColor = Color.FromArgb(214, 173, 88);
            lblLogo.Location = new Point(20, 20);
            lblLogo.Name = "lblLogo";
            lblLogo.Size = new Size(138, 30);
            lblLogo.TabIndex = 0;
            lblLogo.Text = "⬡ POLARITY";
            // 
            // lblPortal
            // 
            lblPortal.AutoSize = true;
            lblPortal.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            lblPortal.ForeColor = Color.FromArgb(125, 151, 185);
            lblPortal.Location = new Point(24, 52);
            lblPortal.Name = "lblPortal";
            lblPortal.Size = new Size(128, 15);
            lblPortal.TabIndex = 1;
            lblPortal.Text = "POLARITY ERP SYSTEM";
            // 
            // btnNavActive
            // 
            btnNavActive.BackColor = Color.FromArgb(27, 41, 59);
            btnNavActive.FlatAppearance.BorderSize = 0;
            btnNavActive.FlatStyle = FlatStyle.Flat;
            btnNavActive.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnNavActive.ForeColor = Color.FromArgb(214, 173, 88);
            btnNavActive.Location = new Point(12, 92);
            btnNavActive.Name = "btnNavActive";
            btnNavActive.Size = new Size(216, 42);
            btnNavActive.TabIndex = 2;
            btnNavActive.Text = "  Subscriptions Management";
            btnNavActive.TextAlign = ContentAlignment.MiddleLeft;
            btnNavActive.UseVisualStyleBackColor = false;
            // 
            // pnlTopbar
            // 
            pnlTopbar.BackColor = Color.FromArgb(11, 25, 45);
            pnlTopbar.Controls.Add(btnLogout);
            pnlTopbar.Controls.Add(lblContext);
            pnlTopbar.Dock = DockStyle.Top;
            pnlTopbar.Location = new Point(240, 0);
            pnlTopbar.Name = "pnlTopbar";
            pnlTopbar.Size = new Size(1040, 60);
            pnlTopbar.TabIndex = 1;
            // 
            // lblContext
            // 
            lblContext.AutoSize = true;
            lblContext.Font = new Font("Segoe UI", 9.5F);
            lblContext.ForeColor = Color.FromArgb(125, 151, 185);
            lblContext.Location = new Point(28, 21);
            lblContext.Name = "lblContext";
            lblContext.Size = new Size(220, 17);
            lblContext.TabIndex = 0;
            lblContext.Text = "Polarity – ERP System  •  Subscriptions Management";
            // 
            // btnLogout
            // 
            btnLogout.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnLogout.BackColor = Color.FromArgb(20, 37, 60);
            btnLogout.FlatAppearance.BorderColor = Color.FromArgb(39, 55, 76);
            btnLogout.FlatStyle = FlatStyle.Flat;
            btnLogout.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnLogout.ForeColor = Color.White;
            btnLogout.Location = new Point(920, 13);
            btnLogout.Name = "btnLogout";
            btnLogout.Size = new Size(92, 34);
            btnLogout.TabIndex = 1;
            btnLogout.Text = "Logout";
            btnLogout.UseVisualStyleBackColor = false;
            btnLogout.Click += btnLogout_Click;
            // 
            // pnlHeader
            // 
            pnlHeader.BackColor = Color.FromArgb(8, 20, 38);
            pnlHeader.Controls.Add(btnRefresh);
            pnlHeader.Controls.Add(btnPrimary);
            pnlHeader.Controls.Add(lblSubtitle);
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Location = new Point(240, 60);
            pnlHeader.Name = "pnlHeader";
            pnlHeader.Size = new Size(1040, 82);
            pnlHeader.TabIndex = 2;
            // 
            // lblTitle
            // 
            lblTitle.AutoSize = true;
            lblTitle.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(28, 16);
            lblTitle.Name = "lblTitle";
            lblTitle.Size = new Size(260, 32);
            lblTitle.TabIndex = 0;
            lblTitle.Text = "Subscriptions Management";
            // 
            // lblSubtitle
            // 
            lblSubtitle.AutoSize = true;
            lblSubtitle.Font = new Font("Segoe UI", 9.5F);
            lblSubtitle.ForeColor = Color.FromArgb(125, 151, 185);
            lblSubtitle.Location = new Point(30, 50);
            lblSubtitle.Name = "lblSubtitle";
            lblSubtitle.Size = new Size(340, 17);
            lblSubtitle.TabIndex = 1;
            lblSubtitle.Text = "Manage tenant subscription plans, billing cycles, and renewals.";
            // 
            // btnPrimary
            // 
            btnPrimary.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnPrimary.BackColor = Color.FromArgb(214, 173, 88);
            btnPrimary.FlatAppearance.BorderSize = 0;
            btnPrimary.FlatStyle = FlatStyle.Flat;
            btnPrimary.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnPrimary.ForeColor = Color.FromArgb(8, 20, 38);
            btnPrimary.Location = new Point(738, 22);
            btnPrimary.Name = "btnPrimary";
            btnPrimary.Size = new Size(168, 36);
            btnPrimary.TabIndex = 2;
            btnPrimary.Text = "+ Assign Plan";
            btnPrimary.UseVisualStyleBackColor = false;
            // 
            // btnRefresh
            // 
            btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRefresh.BackColor = Color.FromArgb(20, 37, 60);
            btnRefresh.FlatAppearance.BorderColor = Color.FromArgb(39, 55, 76);
            btnRefresh.FlatStyle = FlatStyle.Flat;
            btnRefresh.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnRefresh.ForeColor = Color.White;
            btnRefresh.Location = new Point(916, 22);
            btnRefresh.Name = "btnRefresh";
            btnRefresh.Size = new Size(96, 36);
            btnRefresh.TabIndex = 3;
            btnRefresh.Text = "↻ Refresh";
            btnRefresh.UseVisualStyleBackColor = false;
            // 
            // pnlCards
            // 
            pnlCards.BackColor = Color.FromArgb(8, 20, 38);
            pnlCards.Controls.Add(pnlCard4);
            pnlCards.Controls.Add(pnlCard3);
            pnlCards.Controls.Add(pnlCard2);
            pnlCards.Controls.Add(pnlCard1);
            pnlCards.Dock = DockStyle.Top;
            pnlCards.Location = new Point(240, 142);
            pnlCards.Name = "pnlCards";
            pnlCards.Size = new Size(1040, 102);
            pnlCards.TabIndex = 3;
            // 
            // pnlCard1
            // 
            pnlCard1.BackColor = Color.FromArgb(16, 31, 52);
            pnlCard1.Controls.Add(lblCardValue1);
            pnlCard1.Controls.Add(lblCardTitle1);
            pnlCard1.Controls.Add(pnlAccent1);
            pnlCard1.Location = new Point(28, 6);
            pnlCard1.Name = "pnlCard1";
            pnlCard1.Size = new Size(234, 84);
            pnlCard1.TabIndex = 0;
            // 
            // pnlAccent1
            // 
            pnlAccent1.BackColor = Color.FromArgb(214, 173, 88);
            pnlAccent1.Dock = DockStyle.Top;
            pnlAccent1.Location = new Point(0, 0);
            pnlAccent1.Name = "pnlAccent1";
            pnlAccent1.Size = new Size(234, 3);
            pnlAccent1.TabIndex = 0;
            // 
            // lblCardTitle1
            // 
            lblCardTitle1.AutoSize = true;
            lblCardTitle1.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            lblCardTitle1.ForeColor = Color.FromArgb(125, 151, 185);
            lblCardTitle1.Location = new Point(16, 14);
            lblCardTitle1.Name = "lblCardTitle1";
            lblCardTitle1.Size = new Size(110, 15);
            lblCardTitle1.TabIndex = 1;
            lblCardTitle1.Text = "Monthly Revenue";
            // 
            // lblCardValue1
            // 
            lblCardValue1.AutoSize = true;
            lblCardValue1.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            lblCardValue1.ForeColor = Color.White;
            lblCardValue1.Location = new Point(14, 38);
            lblCardValue1.Name = "lblCardValue1";
            lblCardValue1.Size = new Size(40, 32);
            lblCardValue1.TabIndex = 2;
            lblCardValue1.Text = "0";
            // 
            // pnlCard2
            // 
            pnlCard2.BackColor = Color.FromArgb(16, 31, 52);
            pnlCard2.Controls.Add(lblCardValue2);
            pnlCard2.Controls.Add(lblCardTitle2);
            pnlCard2.Controls.Add(pnlAccent2);
            pnlCard2.Location = new Point(278, 6);
            pnlCard2.Name = "pnlCard2";
            pnlCard2.Size = new Size(234, 84);
            pnlCard2.TabIndex = 1;
            // 
            // pnlAccent2
            // 
            pnlAccent2.BackColor = Color.FromArgb(76, 190, 145);
            pnlAccent2.Dock = DockStyle.Top;
            pnlAccent2.Location = new Point(0, 0);
            pnlAccent2.Name = "pnlAccent2";
            pnlAccent2.Size = new Size(234, 3);
            pnlAccent2.TabIndex = 0;
            // 
            // lblCardTitle2
            // 
            lblCardTitle2.AutoSize = true;
            lblCardTitle2.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            lblCardTitle2.ForeColor = Color.FromArgb(125, 151, 185);
            lblCardTitle2.Location = new Point(16, 14);
            lblCardTitle2.Name = "lblCardTitle2";
            lblCardTitle2.Size = new Size(110, 15);
            lblCardTitle2.TabIndex = 1;
            lblCardTitle2.Text = "Active Subscriptions";
            // 
            // lblCardValue2
            // 
            lblCardValue2.AutoSize = true;
            lblCardValue2.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            lblCardValue2.ForeColor = Color.White;
            lblCardValue2.Location = new Point(14, 38);
            lblCardValue2.Name = "lblCardValue2";
            lblCardValue2.Size = new Size(40, 32);
            lblCardValue2.TabIndex = 2;
            lblCardValue2.Text = "0";
            // 
            // pnlCard3
            // 
            pnlCard3.BackColor = Color.FromArgb(16, 31, 52);
            pnlCard3.Controls.Add(lblCardValue3);
            pnlCard3.Controls.Add(lblCardTitle3);
            pnlCard3.Controls.Add(pnlAccent3);
            pnlCard3.Location = new Point(528, 6);
            pnlCard3.Name = "pnlCard3";
            pnlCard3.Size = new Size(234, 84);
            pnlCard3.TabIndex = 2;
            // 
            // pnlAccent3
            // 
            pnlAccent3.BackColor = Color.FromArgb(96, 160, 230);
            pnlAccent3.Dock = DockStyle.Top;
            pnlAccent3.Location = new Point(0, 0);
            pnlAccent3.Name = "pnlAccent3";
            pnlAccent3.Size = new Size(234, 3);
            pnlAccent3.TabIndex = 0;
            // 
            // lblCardTitle3
            // 
            lblCardTitle3.AutoSize = true;
            lblCardTitle3.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            lblCardTitle3.ForeColor = Color.FromArgb(125, 151, 185);
            lblCardTitle3.Location = new Point(16, 14);
            lblCardTitle3.Name = "lblCardTitle3";
            lblCardTitle3.Size = new Size(110, 15);
            lblCardTitle3.TabIndex = 1;
            lblCardTitle3.Text = "Trial Accounts";
            // 
            // lblCardValue3
            // 
            lblCardValue3.AutoSize = true;
            lblCardValue3.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            lblCardValue3.ForeColor = Color.White;
            lblCardValue3.Location = new Point(14, 38);
            lblCardValue3.Name = "lblCardValue3";
            lblCardValue3.Size = new Size(40, 32);
            lblCardValue3.TabIndex = 2;
            lblCardValue3.Text = "0";
            // 
            // pnlCard4
            // 
            pnlCard4.BackColor = Color.FromArgb(16, 31, 52);
            pnlCard4.Controls.Add(lblCardValue4);
            pnlCard4.Controls.Add(lblCardTitle4);
            pnlCard4.Controls.Add(pnlAccent4);
            pnlCard4.Location = new Point(778, 6);
            pnlCard4.Name = "pnlCard4";
            pnlCard4.Size = new Size(234, 84);
            pnlCard4.TabIndex = 3;
            // 
            // pnlAccent4
            // 
            pnlAccent4.BackColor = Color.FromArgb(240, 180, 70);
            pnlAccent4.Dock = DockStyle.Top;
            pnlAccent4.Location = new Point(0, 0);
            pnlAccent4.Name = "pnlAccent4";
            pnlAccent4.Size = new Size(234, 3);
            pnlAccent4.TabIndex = 0;
            // 
            // lblCardTitle4
            // 
            lblCardTitle4.AutoSize = true;
            lblCardTitle4.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            lblCardTitle4.ForeColor = Color.FromArgb(125, 151, 185);
            lblCardTitle4.Location = new Point(16, 14);
            lblCardTitle4.Name = "lblCardTitle4";
            lblCardTitle4.Size = new Size(110, 15);
            lblCardTitle4.TabIndex = 1;
            lblCardTitle4.Text = "Expiring Soon";
            // 
            // lblCardValue4
            // 
            lblCardValue4.AutoSize = true;
            lblCardValue4.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            lblCardValue4.ForeColor = Color.White;
            lblCardValue4.Location = new Point(14, 38);
            lblCardValue4.Name = "lblCardValue4";
            lblCardValue4.Size = new Size(40, 32);
            lblCardValue4.TabIndex = 2;
            lblCardValue4.Text = "0";
            // 
            // pnlToolbar
            // 
            pnlToolbar.BackColor = Color.FromArgb(8, 20, 38);
            pnlToolbar.Controls.Add(cboFilter);
            pnlToolbar.Controls.Add(txtSearch);
            pnlToolbar.Dock = DockStyle.Top;
            pnlToolbar.Location = new Point(240, 244);
            pnlToolbar.Name = "pnlToolbar";
            pnlToolbar.Size = new Size(1040, 52);
            pnlToolbar.TabIndex = 4;
            // 
            // txtSearch
            // 
            txtSearch.BackColor = Color.FromArgb(17, 33, 53);
            txtSearch.BorderStyle = BorderStyle.FixedSingle;
            txtSearch.Font = new Font("Segoe UI", 10F);
            txtSearch.ForeColor = Color.White;
            txtSearch.Location = new Point(28, 10);
            txtSearch.Name = "txtSearch";
            txtSearch.PlaceholderText = "Search Subscriptions Management...";
            txtSearch.Size = new Size(320, 25);
            txtSearch.TabIndex = 0;
            // 
            // cboFilter
            // 
            cboFilter.BackColor = Color.FromArgb(17, 33, 53);
            cboFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            cboFilter.FlatStyle = FlatStyle.Flat;
            cboFilter.Font = new Font("Segoe UI", 10F);
            cboFilter.ForeColor = Color.White;
            cboFilter.FormattingEnabled = true;
            cboFilter.Items.Add("All Plans");
            cboFilter.Items.Add("Micro Enterprise");
            cboFilter.Items.Add("Small Enterprise");
            cboFilter.Items.Add("Medium Enterprise");
            cboFilter.Location = new Point(362, 10);
            cboFilter.Name = "cboFilter";
            cboFilter.Size = new Size(190, 25);
            cboFilter.TabIndex = 1;
            // 
            // pnlContent
            // 
            pnlContent.BackColor = Color.FromArgb(8, 20, 38);
            pnlContent.Controls.Add(dgvMain);
            pnlContent.Dock = DockStyle.Fill;
            pnlContent.Location = new Point(240, 296);
            pnlContent.Name = "pnlContent";
            pnlContent.Padding = new Padding(28, 4, 28, 24);
            pnlContent.Size = new Size(1040, 464);
            pnlContent.TabIndex = 5;
            // 
            // dgvMain
            // 
            dgvMain.AllowUserToAddRows = false;
            dgvMain.AllowUserToDeleteRows = false;
            dgvMain.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvMain.BackgroundColor = Color.FromArgb(16, 31, 52);
            dgvMain.BorderStyle = BorderStyle.None;
            dgvMain.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            headerStyle.BackColor = Color.FromArgb(11, 25, 45);
            headerStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            headerStyle.ForeColor = Color.FromArgb(125, 151, 185);
            dgvMain.ColumnHeadersDefaultCellStyle = headerStyle;
            dgvMain.ColumnHeadersHeight = 40;
            dgvMain.Columns.Add(colCompanyName);
            dgvMain.Columns.Add(colPlanName);
            dgvMain.Columns.Add(colBillingCycle);
            dgvMain.Columns.Add(colMonthlyPrice);
            dgvMain.Columns.Add(colRenewalDate);
            dgvMain.Columns.Add(colStatus);
            cellStyle.BackColor = Color.FromArgb(16, 31, 52);
            cellStyle.Font = new Font("Segoe UI", 9.5F);
            cellStyle.ForeColor = Color.White;
            cellStyle.SelectionBackColor = Color.FromArgb(27, 41, 59);
            cellStyle.SelectionForeColor = Color.FromArgb(214, 173, 88);
            dgvMain.DefaultCellStyle = cellStyle;
            dgvMain.Dock = DockStyle.Fill;
            dgvMain.EnableHeadersVisualStyles = false;
            dgvMain.GridColor = Color.FromArgb(39, 55, 76);
            dgvMain.Location = new Point(28, 4);
            dgvMain.Name = "dgvMain";
            dgvMain.ReadOnly = true;
            dgvMain.RowHeadersVisible = false;
            dgvMain.RowTemplate.Height = 36;
            dgvMain.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvMain.Size = new Size(984, 436);
            dgvMain.TabIndex = 0;
            // 
            // colCompanyName
            // 
            colCompanyName.HeaderText = "Company";
            colCompanyName.Name = "colCompanyName";
            colCompanyName.ReadOnly = true;
            // 
            // colPlanName
            // 
            colPlanName.HeaderText = "Plan";
            colPlanName.Name = "colPlanName";
            colPlanName.ReadOnly = true;
            // 
            // colBillingCycle
            // 
            colBillingCycle.HeaderText = "Billing Cycle";
            colBillingCycle.Name = "colBillingCycle";
            colBillingCycle.ReadOnly = true;
            // 
            // colMonthlyPrice
            // 
            colMonthlyPrice.HeaderText = "Monthly Price";
            colMonthlyPrice.Name = "colMonthlyPrice";
            colMonthlyPrice.ReadOnly = true;
            // 
            // colRenewalDate
            // 
            colRenewalDate.HeaderText = "Renewal Date";
            colRenewalDate.Name = "colRenewalDate";
            colRenewalDate.ReadOnly = true;
            // 
            // colStatus
            // 
            colStatus.HeaderText = "Status";
            colStatus.Name = "colStatus";
            colStatus.ReadOnly = true;
            // 
            // SubscriptionsManagementForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = Color.FromArgb(8, 20, 38);
            ClientSize = new Size(1280, 760);
            Controls.Add(pnlContent);
            Controls.Add(pnlToolbar);
            Controls.Add(pnlCards);
            Controls.Add(pnlHeader);
            Controls.Add(pnlTopbar);
            Controls.Add(pnlSidebar);
            ForeColor = Color.White;
            Name = "SubscriptionsManagementForm";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Polarity – ERP System | Subscriptions Management";
            pnlSidebar.ResumeLayout(false);
            pnlSidebar.PerformLayout();
            pnlTopbar.ResumeLayout(false);
            pnlTopbar.PerformLayout();
            pnlHeader.ResumeLayout(false);
            pnlHeader.PerformLayout();
            pnlCards.ResumeLayout(false);
            pnlCard1.ResumeLayout(false);
            pnlCard1.PerformLayout();
            pnlCard2.ResumeLayout(false);
            pnlCard2.PerformLayout();
            pnlCard3.ResumeLayout(false);
            pnlCard3.PerformLayout();
            pnlCard4.ResumeLayout(false);
            pnlCard4.PerformLayout();
            pnlToolbar.ResumeLayout(false);
            pnlToolbar.PerformLayout();
            pnlContent.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)dgvMain).EndInit();
            ResumeLayout(false);
        }

        #endregion

        private Panel pnlSidebar;
        private Label lblLogo;
        private Label lblPortal;
        private Button btnNavActive;
        private Panel pnlTopbar;
        private Label lblContext;
        private Button btnLogout;
        private Panel pnlHeader;
        private Label lblTitle;
        private Label lblSubtitle;
        private Button btnPrimary;
        private Button btnRefresh;
        private Panel pnlCards;
        private Panel pnlCard1;
        private Panel pnlAccent1;
        private Label lblCardTitle1;
        private Label lblCardValue1;
        private Panel pnlCard2;
        private Panel pnlAccent2;
        private Label lblCardTitle2;
        private Label lblCardValue2;
        private Panel pnlCard3;
        private Panel pnlAccent3;
        private Label lblCardTitle3;
        private Label lblCardValue3;
        private Panel pnlCard4;
        private Panel pnlAccent4;
        private Label lblCardTitle4;
        private Label lblCardValue4;
        private Panel pnlToolbar;
        private TextBox txtSearch;
        private ComboBox cboFilter;
        private Panel pnlContent;
        private DataGridView dgvMain;
        private DataGridViewTextBoxColumn colCompanyName;
        private DataGridViewTextBoxColumn colPlanName;
        private DataGridViewTextBoxColumn colBillingCycle;
        private DataGridViewTextBoxColumn colMonthlyPrice;
        private DataGridViewTextBoxColumn colRenewalDate;
        private DataGridViewTextBoxColumn colStatus;
    }
}