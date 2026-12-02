using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using Polarity.WinForms.Services;

namespace Polarity.WinForms
{
    public partial class LoginForm : Form
    {
        public LoginForm()
        {
            InitializeComponent();

            SetupLoginControls();

        }
        private void SetupLoginControls()
        {
            // Email label
            Label lblEmail = new Label
            {
                Name = "lblEmail",
                Text = "Work email",
                ForeColor = Color.FromArgb(220, 230, 245),
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                AutoSize = true,
                BackColor = Color.Transparent,
                Location = new Point(
                    txtEmail.Left,
                    txtEmail.Top - 25)
            };

            // Password label
            Label lblPassword = new Label
            {
                Name = "lblPassword",
                Text = "Password",
                ForeColor = Color.FromArgb(220, 230, 245),
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                AutoSize = true,
                BackColor = Color.Transparent,
                Location = new Point(
                    txtPassword.Left,
                    txtPassword.Top - 25)
            };

            // Remember me checkbox
            CheckBox chkRemember = new CheckBox
            {
                Name = "chkRemember",
                Text = "Remember me",
                ForeColor = Color.FromArgb(148, 163, 184),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9),
                AutoSize = true,
                Location = new Point(
                    txtPassword.Left,
                    txtPassword.Bottom + 20)
            };

            // Forgot password label
            Label lblForgotPassword = new Label
            {
                Name = "lblForgotPassword",
                Text = "Forgot password?",
                ForeColor = Color.FromArgb(214, 173, 88),
                Font = new Font("Segoe UI", 9),
                AutoSize = true,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };

            lblForgotPassword.Location = new Point(
                txtPassword.Right - lblForgotPassword.PreferredWidth,
                txtPassword.Bottom + 22);

            // Add controls to login panel
            pnlLogin.Controls.Add(lblEmail);
            pnlLogin.Controls.Add(lblPassword);
            pnlLogin.Controls.Add(chkRemember);
            pnlLogin.Controls.Add(lblForgotPassword);
        }
        private void label2_Click(object sender, EventArgs e)
        {

        }


        private async void btnLogin_Click(object sender, EventArgs e)
        {
            string email = txtEmail.Text.Trim();
            string password = txtPassword.Text;

            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password))
            {
                MessageBox.Show("Please enter your email and password.");
                return;
            }

            btnLogin.Enabled = false;
            btnLogin.Text = "Signing in...";

            try
            {
                AuthApiService authService = new AuthApiService();

                LoginResponse? result =
                    await authService.LoginAsync(email, password);

                if (result == null)
                {
                    MessageBox.Show(
                        "Invalid email or password.",
                        "Login Failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                    return;
                }

                CurrentSession = result;

                MessageBox.Show("Welcome, " + result.FullName + "!");

                DashboardForm dashboard = new DashboardForm();
                dashboard.Show();
                this.Hide();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to connect to the server.\n" + ex.Message,
                    "Connection Error"
                );
            }
            finally
            {
                btnLogin.Enabled = true;
                btnLogin.Text = "Sign In";
            }
        }

        public static LoginResponse? CurrentSession { get; private set; }
        private void lblSignIn_Click(object sender, EventArgs e)
        {

        }
    }
}
