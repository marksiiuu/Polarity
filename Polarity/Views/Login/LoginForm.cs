using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Polarity.Services;
using Polarity.Ui;

namespace Polarity
{
    public partial class LoginForm : Form
    {
        private CheckBox _chkRemember = null!;
        private Label _lblForgot = null!;
        private Panel _card = null!;

        public static LoginResponse? CurrentSession { get; private set; }

        public LoginForm()
        {
            InitializeComponent();
            AppBranding.ApplyIcon(this);
            BuildCleanLoginUi();
            FormClosed += (_, _) => Application.Exit();
        }

        private void BuildCleanLoginUi()
        {
            Text = "Polarity ERP — Sign In";
            BackColor = Theme.Navy;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            AcceptButton = btnLogin;

            // ---- Left Brand Panel (54% width) ----
            pnlBrand.BackColor = Color.FromArgb(11, 24, 44);
            pnlBrand.Controls.Clear();
            typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(pnlBrand, true);
            typeof(Panel).GetProperty("ResizeRedraw", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(pnlBrand, true);
            pnlBrand.Paint += DrawBrandBackground;

            var brandIcon = new PictureBox
            {
                Image = AppBranding.LogoImage,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Location = new Point(48, 30),
                Size = new Size(40, 40)
            };
            pnlBrand.Controls.Add(brandIcon);

            lblLogo.Text = "POLARITY";
            lblLogo.Font = new Font("Segoe UI", 18, FontStyle.Bold);
            lblLogo.ForeColor = Theme.Gold;
            lblLogo.Location = new Point(96, 33);
            lblLogo.AutoSize = true;
            pnlBrand.Controls.Add(lblLogo);

            var brandStack = new Panel
            {
                BackColor = Color.Transparent,
                Size = new Size(640, 140),
                Anchor = AnchorStyles.None
            };

            var lblHeadline = new Label
            {
                Text = "Run every operation with clarity.",
                Font = new Font("Segoe UI", 22, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(0, 0)
            };

            var lblDesc = new Label
            {
                Text = "Connect sales, inventory, procurement, people, and finance\nin one unified workspace built for decisive teams.",
                Font = new Font("Segoe UI", 11),
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(2, 54)
            };

            brandStack.Controls.Add(lblHeadline);
            brandStack.Controls.Add(lblDesc);
            pnlBrand.Controls.Add(brandStack);

            // ---- Right Login Panel ----
            pnlLogin.BackColor = Theme.Navy;
            pnlLogin.Controls.Clear();

            _card = new Panel
            {
                Size = new Size(460, 445),
                BackColor = Theme.Navy,
                Anchor = AnchorStyles.None
            };

            var lblWelcome = new Label
            {
                Text = "WELCOME BACK",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                AutoSize = true,
                Location = new Point(0, 0)
            };

            lblSignIn.Text = "Sign in to your workspace";
            lblSignIn.Font = new Font("Segoe UI", 20, FontStyle.Bold);
            lblSignIn.ForeColor = Theme.Text;
            lblSignIn.Location = new Point(-2, 24);
            lblSignIn.AutoSize = true;

            var lblSub = new Label
            {
                Text = "Enter your credentials to access Polarity ERP.",
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Theme.Muted,
                AutoSize = true,
                Location = new Point(0, 72)
            };

            var lblEmail = new Label
            {
                Text = "Work email",
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                ForeColor = Color.FromArgb(220, 230, 245),
                AutoSize = true,
                Location = new Point(0, 120)
            };

            var emailBox = CreateInputBox(txtEmail, "name@polarity.com", false, 144);
            emailBox.TabIndex = 0;
            emailBox.TabStop = true;
            txtEmail.TabIndex = 0;

            var lblPassword = new Label
            {
                Text = "Password",
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                ForeColor = Color.FromArgb(220, 230, 245),
                AutoSize = true,
                Location = new Point(0, 206)
            };

            var passBox = CreateInputBox(txtPassword, "Enter your password", true, 230);
            passBox.TabIndex = 1;
            passBox.TabStop = true;
            txtPassword.TabIndex = 0;

            _chkRemember = new CheckBox
            {
                Name = "chkRemember",
                Text = "Remember me",
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9),
                AutoSize = true,
                TabStop = false,
                Location = new Point(0, 290)
            };

            _lblForgot = new Label
            {
                Name = "lblForgotPassword",
                Text = "Forgot password?",
                ForeColor = Theme.Gold,
                Font = new Font("Segoe UI", 9),
                AutoSize = true,
                Cursor = Cursors.Hand,
                BackColor = Color.Transparent
            };
            _lblForgot.Location = new Point(460 - _lblForgot.PreferredWidth, 292);
            _lblForgot.Click += (_, _) => MessageBox.Show(
                "Please contact your system administrator to reset your password.",
                "Password Reset", MessageBoxButtons.OK, MessageBoxIcon.Information);

            btnLogin.Text = "Sign In";
            btnLogin.Location = new Point(0, 336);
            btnLogin.Size = new Size(460, 48);
            btnLogin.BackColor = Theme.Gold;
            btnLogin.ForeColor = Theme.Navy;
            btnLogin.FlatStyle = FlatStyle.Flat;
            btnLogin.FlatAppearance.BorderSize = 0;
            btnLogin.FlatAppearance.MouseOverBackColor = Theme.GoldDark;
            btnLogin.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            btnLogin.Cursor = Cursors.Hand;

            var lblFooter = new Label
            {
                Text = "© 2026 Polarity ERP  •  Enterprise Resource Planning",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(95, 118, 150),
                AutoSize = true
            };
            lblFooter.Location = new Point((460 - lblFooter.PreferredWidth) / 2, 412);

            _card.Controls.AddRange(new Control[]
            {
                lblWelcome, lblSignIn, lblSub,
                lblEmail, emailBox,
                lblPassword, passBox,
                _chkRemember, _lblForgot,
                btnLogin, lblFooter
            });
            pnlLogin.Controls.Add(_card);

            void LayoutPanels()
            {
                pnlBrand.Width = (int)(ClientSize.Width * 0.54);
                brandStack.Location = new Point(
                    Math.Max(48, (pnlBrand.Width - brandStack.Width) / 2),
                    Math.Max(48, (pnlBrand.Height - brandStack.Height) / 2));
                _card.Location = new Point(
                    Math.Max(24, (pnlLogin.Width - _card.Width) / 2),
                    Math.Max(24, (pnlLogin.Height - _card.Height) / 2));
                pnlBrand.Invalidate();
            }

            Resize += (_, _) => LayoutPanels();
            Load += (_, _) => LayoutPanels();
            Shown += (_, _) =>
            {
                LayoutPanels();
                txtEmail.SelectionStart = txtEmail.TextLength;
                txtEmail.SelectionLength = 0;
                txtPassword.SelectionLength = 0;
            };

            AcceptButton = btnLogin;
            void OnInputKeyDown(object? s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    btnLogin.PerformClick();
                }
            }
            txtEmail.KeyDown += OnInputKeyDown;
            txtPassword.KeyDown += OnInputKeyDown;

            LoadRememberedCredentials();
        }

        private static Panel CreateInputBox(TextBox tb, string placeholder, bool isPassword, int top)
        {
            var box = new Panel
            {
                Location = new Point(0, top),
                Size = new Size(460, 42),
                BackColor = Theme.Input,
                Padding = new Padding(12, 9, 12, 8)
            };
            box.Paint += (_, e) =>
            {
                using var pen = new Pen(Theme.Border, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, box.Width - 1, box.Height - 1);
            };

            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = Theme.Input;
            tb.ForeColor = Theme.Text;
            tb.Font = new Font("Segoe UI", 10.5f);
            tb.PlaceholderText = placeholder;
            tb.PasswordChar = '\0';
            tb.UseSystemPasswordChar = isPassword;
            tb.Dock = DockStyle.Fill;
            box.Controls.Add(tb);

            if (isPassword)
            {
                var lblShow = new Label
                {
                    Text = "Show",
                    Dock = DockStyle.Right,
                    Width = 58,
                    TextAlign = ContentAlignment.MiddleRight,
                    ForeColor = Theme.Muted,
                    Font = new Font("Segoe UI", 9f),
                    Cursor = Cursors.Hand,
                    BackColor = Theme.Input
                };
                lblShow.Click += (_, _) =>
                {
                    bool showing = !tb.UseSystemPasswordChar;
                    tb.PasswordChar = '\0';
                    tb.UseSystemPasswordChar = showing;
                    lblShow.Text = tb.UseSystemPasswordChar ? "Show" : "Hide";
                };
                box.Controls.Add(lblShow);
                tb.BringToFront();
            }

            return box;
        }

        private static void DrawBrandBackground(object? sender, PaintEventArgs e)
        {
            if (sender is not Panel p) return;
            var g = e.Graphics;
            g.Clear(p.BackColor);

            using var gridPen = new Pen(Color.FromArgb(20, 38, 66), 1);
            for (int x = 0; x < p.Width; x += 64)
                g.DrawLine(gridPen, x, 0, x, p.Height);
            for (int y = 0; y < p.Height; y += 64)
                g.DrawLine(gridPen, 0, y, p.Width, y);

            using var borderPen = new Pen(Theme.Border, 1);
            g.DrawLine(borderPen, p.Width - 1, 0, p.Width - 1, p.Height);
        }

        private void label2_Click(object sender, EventArgs e) { }
        private void lblSignIn_Click(object sender, EventArgs e) { }

        private async void btnLogin_Click(object sender, EventArgs e)
        {
            string email = txtEmail.Text.Trim();
            string password = txtPassword.Text;

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                MessageBox.Show("Please enter your email and password.");
                return;
            }

            btnLogin.Enabled = false;
            btnLogin.Text = "Signing in...";

            try
            {
                AuthApiService authService = new AuthApiService();
                var (result, loginError) = await authService.LoginWithDetailsAsync(email, password);

                if (result == null)
                {
                    MessageBox.Show(loginError ?? "Invalid email or password.", "Login Failed",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (result.MustChangePassword)
                {
                    using var dlg = new ChangeTempPasswordDialog(result.Token, password);
                    if (dlg.ShowDialog(this) != DialogResult.OK)
                    {
                        MessageBox.Show("You must change your temporary password before signing in.",
                            "Password Change Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    result.MustChangePassword = false;
                }

                SaveRememberedCredentials(email, password);
                CurrentSession = result;

                Form nextForm = Session.IsInRole(AppRoles.SuperAdmin)
                    ? new MasterAdminForm()
                    : new DashboardForm();
                nextForm.Show();
                this.Hide();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Unable to connect to the server.\n" + ex.Message, "Connection Error");
            }
            finally
            {
                btnLogin.Enabled = true;
                btnLogin.Text = "Sign In";
            }
        }

        private sealed class RememberedLogin
        {
            public string Email { get; set; } = string.Empty;
            public string ProtectedPassword { get; set; } = string.Empty;
        }

        private static string RememberFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Polarity",
            "remember.json");

        private void LoadRememberedCredentials()
        {
            try
            {
                if (!File.Exists(RememberFilePath)) return;
                var data = JsonSerializer.Deserialize<RememberedLogin>(File.ReadAllText(RememberFilePath));
                if (data == null || string.IsNullOrWhiteSpace(data.Email)) return;

                txtEmail.Text = data.Email;
                txtPassword.Text = UnprotectString(data.ProtectedPassword);
                _chkRemember.Checked = true;
            }
            catch
            {
                // Ignore corrupt/unreadable saved credentials
            }
        }

        private void SaveRememberedCredentials(string email, string password)
        {
            try
            {
                if (!_chkRemember.Checked)
                {
                    if (File.Exists(RememberFilePath)) File.Delete(RememberFilePath);
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(RememberFilePath)!);
                var payload = new RememberedLogin
                {
                    Email = email,
                    ProtectedPassword = ProtectString(password)
                };
                File.WriteAllText(RememberFilePath, JsonSerializer.Serialize(payload));
            }
            catch
            {
                // Best-effort persistence
            }
        }

        private static byte[] DeriveKey() =>
            SHA256.HashData(Encoding.UTF8.GetBytes($"{Environment.UserName}|{Environment.MachineName}|PolarityErpRememberKey"));

        private static string ProtectString(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return string.Empty;
            using var aes = Aes.Create();
            aes.Key = DeriveKey();
            aes.GenerateIV();
            using var enc = aes.CreateEncryptor();
            var bytes = Encoding.UTF8.GetBytes(plain);
            var cipher = enc.TransformFinalBlock(bytes, 0, bytes.Length);
            var combined = new byte[aes.IV.Length + cipher.Length];
            Buffer.BlockCopy(aes.IV, 0, combined, 0, aes.IV.Length);
            Buffer.BlockCopy(cipher, 0, combined, aes.IV.Length, cipher.Length);
            return Convert.ToBase64String(combined);
        }

        private static string UnprotectString(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded)) return string.Empty;
            var combined = Convert.FromBase64String(encoded);
            if (combined.Length <= 16) return string.Empty;
            using var aes = Aes.Create();
            aes.Key = DeriveKey();
            var iv = new byte[16];
            var cipher = new byte[combined.Length - 16];
            Buffer.BlockCopy(combined, 0, iv, 0, 16);
            Buffer.BlockCopy(combined, 16, cipher, 0, cipher.Length);
            aes.IV = iv;
            using var dec = aes.CreateDecryptor();
            var plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
            return Encoding.UTF8.GetString(plain);
        }

        private sealed class ChangeTempPasswordDialog : DialogBase
        {
            private readonly string _token;
            private readonly string _currentPw;
            private readonly TextBox _newPw = UiKit.TextBox("New password (8+ chars, Aa1!)", 400);
            private readonly TextBox _confirmPw = UiKit.TextBox("Confirm new password", 400);
            private readonly Button _save;

            public ChangeTempPasswordDialog(string token, string currentPw)
                : base("Password Change Required", 470, 320)
            {
                _token = token;
                _currentPw = currentPw;
                _newPw.UseSystemPasswordChar = true;
                _confirmPw.UseSystemPasswordChar = true;

                var info = UiKit.Label("Your administrator reset your password. Set a new password to continue.", 9.5f, Theme.Muted);
                info.Location = new Point(22, 6);

                var stack = new FlowLayoutPanel { Location = new Point(22, 36), Width = 420, Height = 150, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("New Password *", _newPw, 400));
                stack.Controls.Add(UiKit.Field("Confirm Password *", _confirmPw, 400));
                Body.Controls.Add(info);
                Body.Controls.Add(stack);

                _save = AddFooterButton("Update Password", ButtonKind.Primary, OnSave, 155);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_newPw.Text) || _newPw.Text != _confirmPw.Text)
                {
                    Dialogs.Warn(this, "Passwords do not match.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    var (ok, err) = await new AuthApiService().ChangePasswordAsync(_token, _currentPw, _newPw.Text);
                    if (!ok) { Dialogs.Warn(this, err ?? "Unable to update password."); return; }
                    Dialogs.Info(this, "Password updated successfully.");
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex)
                {
                    Dialogs.Error(this, "Unable to update password.", ex);
                }
                finally { _save.Enabled = true; }
            }
        }
    }
}
