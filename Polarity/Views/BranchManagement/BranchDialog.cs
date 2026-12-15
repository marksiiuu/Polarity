using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class BranchDialog : DialogBase
    {
        private readonly OperationsApiService _api = new();
        private readonly Branch? _editing;
        private readonly TextBox _code = UiKit.TextBox("e.g. BR-MAIN", 400);
        private readonly TextBox _name = UiKit.TextBox("Branch name", 400);
        private readonly TextBox _addr = UiKit.TextBox("Address", 400);
        private readonly TextBox _phone = UiKit.ContactBox("09XXXXXXXXX (11 digits)", 400);
        private readonly TextBox _mgr = UiKit.TextBox("Branch manager name (optional)", 400);
        private readonly CheckBox _headOffice = new() { Text = "Main Branch (Head Office — BR-0001)", Checked = false, ForeColor = Theme.Gold, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };
        private readonly CheckBox _active = new() { Text = "Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
        private readonly Button _save;

        public BranchDialog(Branch? editing = null) : base(editing == null ? "Add Branch" : "Edit Branch", 470, 520)
        {
            _editing = editing;
            _code.ReadOnly = true;
            _code.TabStop = false;
            _code.Text = editing?.BranchCode ?? "Auto-generated (BR-XXXX)";

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Branch Code (Auto)", _code, 400));
            stack.Controls.Add(UiKit.Field("Branch Name *", _name, 400));
            stack.Controls.Add(UiKit.Field("Address", _addr, 400));
            stack.Controls.Add(UiKit.Field("Contact Number", _phone, 400));
            stack.Controls.Add(UiKit.Field("Branch Manager", _mgr, 400));
            stack.Controls.Add(_headOffice);
            stack.Controls.Add(_active);
            Body.Controls.Add(stack);

            if (editing != null)
            {
                _code.Text = editing.BranchCode;
                _name.Text = editing.BranchName;
                _addr.Text = editing.Address ?? "";
                _phone.Text = editing.ContactNumber ?? "";
                _mgr.Text = editing.ManagerName ?? "";
                _headOffice.Checked = editing.IsHeadOffice;
                _active.Checked = editing.IsActive;
            }

            _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                Dialogs.Warn(this, "Branch name is required.");
                return;
            }
            if (!UiKit.IsValidContact(_phone.Text))
            {
                Dialogs.Warn(this, "Contact number must be exactly 11 digits (numbers only).");
                return;
            }
            _save.Enabled = false;
            try
            {
                var b = new Branch
                {
                    BranchCode = _code.Text.Trim(),
                    BranchName = _name.Text.Trim(),
                    Address = _addr.Text.Trim(),
                    ContactNumber = _phone.Text.Trim(),
                    ManagerName = _mgr.Text.Trim(),
                    IsHeadOffice = _headOffice.Checked,
                    IsActive = _active.Checked
                };
                if (_editing == null) await _api.CreateBranchAsync(b);
                else await _api.UpdateBranchAsync(_editing.BranchId, b);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save branch.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}

