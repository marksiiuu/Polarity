namespace Polarity
{
    partial class DashboardForm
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
            components = new System.ComponentModel.Container();
            pnlSidebarHost = new Panel();
            lblDesignerLogo = new Label();
            lblDesignerSub = new Label();
            btnDesignerNav = new Button();
            pnlTopbar = new Panel();
            lblContext = new Label();
            _cboBranch = new ComboBox();
            btnTerms = new Button();
            btnSignOut = new Button();
            _pnlContent = new Panel();
            pnlSidebarHost.SuspendLayout();
            pnlTopbar.SuspendLayout();
            SuspendLayout();
            // 
            // pnlSidebarHost
            // 
            pnlSidebarHost.BackColor = Color.FromArgb(11, 25, 45);
            pnlSidebarHost.Controls.Add(btnDesignerNav);
            pnlSidebarHost.Controls.Add(lblDesignerSub);
            pnlSidebarHost.Controls.Add(lblDesignerLogo);
            pnlSidebarHost.Dock = DockStyle.Left;
            pnlSidebarHost.Location = new Point(0, 0);
            pnlSidebarHost.Name = "pnlSidebarHost";
            pnlSidebarHost.Size = new Size(270, 760);
            pnlSidebarHost.TabIndex = 0;
            // 
            // lblDesignerLogo
            // 
            lblDesignerLogo.AutoSize = true;
            lblDesignerLogo.Font = new Font("Segoe UI", 16F, FontStyle.Bold);
            lblDesignerLogo.ForeColor = Color.FromArgb(214, 173, 88);
            lblDesignerLogo.Location = new Point(22, 20);
            lblDesignerLogo.Name = "lblDesignerLogo";
            lblDesignerLogo.Size = new Size(138, 30);
            lblDesignerLogo.TabIndex = 0;
            lblDesignerLogo.Text = "⬡ POLARITY";
            // 
            // lblDesignerSub
            // 
            lblDesignerSub.AutoSize = true;
            lblDesignerSub.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            lblDesignerSub.ForeColor = Color.FromArgb(125, 151, 185);
            lblDesignerSub.Location = new Point(26, 54);
            lblDesignerSub.Name = "lblDesignerSub";
            lblDesignerSub.Size = new Size(128, 15);
            lblDesignerSub.TabIndex = 1;
            lblDesignerSub.Text = "POLARITY ERP SYSTEM";
            // 
            // btnDesignerNav
            // 
            btnDesignerNav.BackColor = Color.FromArgb(27, 41, 59);
            btnDesignerNav.FlatAppearance.BorderSize = 0;
            btnDesignerNav.FlatStyle = FlatStyle.Flat;
            btnDesignerNav.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnDesignerNav.ForeColor = Color.FromArgb(214, 173, 88);
            btnDesignerNav.Location = new Point(12, 96);
            btnDesignerNav.Name = "btnDesignerNav";
            btnDesignerNav.Size = new Size(246, 42);
            btnDesignerNav.TabIndex = 2;
            btnDesignerNav.Text = "  ▦  Dashboard Overview";
            btnDesignerNav.TextAlign = ContentAlignment.MiddleLeft;
            btnDesignerNav.UseVisualStyleBackColor = false;
            // 
            // pnlTopbar
            // 
            pnlTopbar.BackColor = Color.FromArgb(11, 25, 45);
            pnlTopbar.Controls.Add(btnSignOut);
            pnlTopbar.Controls.Add(btnTerms);
            pnlTopbar.Controls.Add(_cboBranch);
            pnlTopbar.Controls.Add(lblContext);
            pnlTopbar.Dock = DockStyle.Top;
            pnlTopbar.Location = new Point(270, 0);
            pnlTopbar.Name = "pnlTopbar";
            pnlTopbar.Padding = new Padding(28, 12, 28, 12);
            pnlTopbar.Size = new Size(1010, 64);
            pnlTopbar.TabIndex = 1;
            // 
            // lblContext
            // 
            lblContext.AutoSize = true;
            lblContext.Font = new Font("Segoe UI", 9.5F);
            lblContext.ForeColor = Color.FromArgb(125, 151, 185);
            lblContext.Location = new Point(28, 22);
            lblContext.Name = "lblContext";
            lblContext.Size = new Size(180, 17);
            lblContext.TabIndex = 0;
            lblContext.Text = "Company • Dashboard";
            // 
            // _cboBranch
            // 
            _cboBranch.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _cboBranch.BackColor = Color.FromArgb(17, 33, 53);
            _cboBranch.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboBranch.FlatStyle = FlatStyle.Flat;
            _cboBranch.Font = new Font("Segoe UI", 9.5F);
            _cboBranch.ForeColor = Color.White;
            _cboBranch.FormattingEnabled = true;
            _cboBranch.Items.AddRange(new object[] { "● Main Branch" });
            _cboBranch.Location = new Point(599, 17);
            _cboBranch.Name = "_cboBranch";
            _cboBranch.Size = new Size(175, 24);
            _cboBranch.TabIndex = 1;
            // 
            // btnTerms
            // 
            btnTerms.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnTerms.BackColor = Color.FromArgb(20, 37, 60);
            btnTerms.FlatAppearance.BorderColor = Color.FromArgb(39, 55, 76);
            btnTerms.FlatStyle = FlatStyle.Flat;
            btnTerms.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnTerms.ForeColor = Color.White;
            btnTerms.Location = new Point(784, 15);
            btnTerms.Name = "btnTerms";
            btnTerms.Size = new Size(88, 34);
            btnTerms.TabIndex = 2;
            btnTerms.Text = "Terms";
            btnTerms.UseVisualStyleBackColor = false;
            btnTerms.Click += btnTerms_Click;
            // 
            // btnSignOut
            // 
            btnSignOut.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSignOut.BackColor = Color.FromArgb(20, 37, 60);
            btnSignOut.FlatAppearance.BorderColor = Color.FromArgb(39, 55, 76);
            btnSignOut.FlatStyle = FlatStyle.Flat;
            btnSignOut.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnSignOut.ForeColor = Color.White;
            btnSignOut.Location = new Point(882, 15);
            btnSignOut.Name = "btnSignOut";
            btnSignOut.Size = new Size(100, 34);
            btnSignOut.TabIndex = 3;
            btnSignOut.Text = "Logout";
            btnSignOut.UseVisualStyleBackColor = false;
            btnSignOut.Click += btnSignOut_Click;
            // 
            // _pnlContent
            // 
            _pnlContent.BackColor = Color.FromArgb(8, 20, 38);
            _pnlContent.Dock = DockStyle.Fill;
            _pnlContent.Location = new Point(270, 64);
            _pnlContent.Name = "_pnlContent";
            _pnlContent.Size = new Size(1010, 696);
            _pnlContent.TabIndex = 2;
            // 
            // DashboardForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = Color.FromArgb(8, 20, 38);
            ClientSize = new Size(1280, 760);
            Controls.Add(_pnlContent);
            Controls.Add(pnlTopbar);
            Controls.Add(pnlSidebarHost);
            ForeColor = Color.White;
            MinimumSize = new Size(1240, 720);
            Name = "DashboardForm";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Polarity ERP";
            WindowState = FormWindowState.Maximized;
            pnlSidebarHost.ResumeLayout(false);
            pnlSidebarHost.PerformLayout();
            pnlTopbar.ResumeLayout(false);
            pnlTopbar.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        private Panel pnlSidebarHost;
        private Label lblDesignerLogo;
        private Label lblDesignerSub;
        private Button btnDesignerNav;
        private Panel pnlTopbar;
        private Label lblContext;
        private ComboBox _cboBranch;
        private Button btnTerms;
        private Button btnSignOut;
        private Panel _pnlContent;
    }
}