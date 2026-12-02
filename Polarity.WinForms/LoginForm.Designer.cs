namespace Polarity.WinForms
{
    partial class LoginForm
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
            pnlBrand = new Panel();
            lblLogo = new Label();
            pnlLogin = new Panel();
            lblSignIn = new Label();
            txtEmail = new TextBox();
            txtPassword = new TextBox();
            btnLogin = new Button();
            pnlBrand.SuspendLayout();
            pnlLogin.SuspendLayout();
            SuspendLayout();
            // 
            // pnlBrand
            // 
            pnlBrand.BackColor = Color.FromArgb(16, 29, 48);
            pnlBrand.Controls.Add(lblLogo);
            pnlBrand.Dock = DockStyle.Left;
            pnlBrand.Location = new Point(0, 0);
            pnlBrand.Name = "pnlBrand";
            pnlBrand.Size = new Size(600, 603);
            pnlBrand.TabIndex = 0;
            // 
            // lblLogo
            // 
            lblLogo.AutoSize = true;
            lblLogo.BackColor = Color.Transparent;
            lblLogo.Font = new Font("Segoe UI", 19.8000011F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lblLogo.ForeColor = Color.FromArgb(214, 173, 88);
            lblLogo.Location = new Point(141, 57);
            lblLogo.Name = "lblLogo";
            lblLogo.Size = new Size(184, 46);
            lblLogo.TabIndex = 1;
            lblLogo.Text = "POLARITY";
            lblLogo.Click += label2_Click;
            // 
            // pnlLogin
            // 
            pnlLogin.Controls.Add(btnLogin);
            pnlLogin.Controls.Add(txtPassword);
            pnlLogin.Controls.Add(txtEmail);
            pnlLogin.Controls.Add(lblSignIn);
            pnlLogin.Dock = DockStyle.Fill;
            pnlLogin.Location = new Point(600, 0);
            pnlLogin.Name = "pnlLogin";
            pnlLogin.Size = new Size(482, 603);
            pnlLogin.TabIndex = 1;
            // 
            // lblSignIn
            // 
            lblSignIn.AutoSize = true;
            lblSignIn.BackColor = Color.Transparent;
            lblSignIn.Font = new Font("Segoe UI", 19.8000011F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lblSignIn.ForeColor = Color.White;
            lblSignIn.Location = new Point(20, 87);
            lblSignIn.Name = "lblSignIn";
            lblSignIn.Size = new Size(435, 46);
            lblSignIn.TabIndex = 2;
            lblSignIn.Text = "Sign in to your workspace";
            lblSignIn.Click += lblSignIn_Click;
            // 
            // txtEmail
            // 
            txtEmail.Location = new Point(35, 224);
            txtEmail.Name = "txtEmail";
            txtEmail.Size = new Size(420, 27);
            txtEmail.TabIndex = 3;
            // 
            // txtPassword
            // 
            txtPassword.Location = new Point(35, 291);
            txtPassword.Name = "txtPassword";
            txtPassword.PasswordChar = '*';
            txtPassword.Size = new Size(420, 27);
            txtPassword.TabIndex = 4;
            txtPassword.UseSystemPasswordChar = true;
            // 
            // btnLogin
            // 
            btnLogin.BackColor = Color.FromArgb(214, 173, 88);
            btnLogin.FlatStyle = FlatStyle.Flat;
            btnLogin.ForeColor = Color.FromArgb(8, 20, 38);
            btnLogin.Location = new Point(35, 354);
            btnLogin.Name = "btnLogin";
            btnLogin.Size = new Size(420, 55);
            btnLogin.TabIndex = 5;
            btnLogin.Text = "Sign In";
            btnLogin.UseVisualStyleBackColor = false;
            btnLogin.Click += btnLogin_Click;
            // 
            // LoginForm
            // 
            AutoScaleDimensions = new SizeF(8F, 20F);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = Color.FromArgb(8, 20, 38);
            ClientSize = new Size(1082, 603);
            Controls.Add(pnlLogin);
            Controls.Add(pnlBrand);
            MinimumSize = new Size(1100, 650);
            Name = "LoginForm";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Polarity";
            WindowState = FormWindowState.Maximized;
            pnlBrand.ResumeLayout(false);
            pnlBrand.PerformLayout();
            pnlLogin.ResumeLayout(false);
            pnlLogin.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        private Panel pnlBrand;
        private Label lblLogo;
        private Panel pnlLogin;
        private Label lblSignIn;
        private Button btnLogin;
        private TextBox txtPassword;
        private TextBox txtEmail;
    }
}