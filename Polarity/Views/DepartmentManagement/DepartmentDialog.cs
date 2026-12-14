using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class DepartmentDialog : DialogBase
    {
        private readonly HrApiService _api = new();
        private readonly Department? _editing;
        private readonly TextBox _code = UiKit.TextBox("e.g. DEPT-IT", 400);
        private readonly TextBox _name = UiKit.TextBox("Department name", 400);
        private readonly TextBox _desc = UiKit.TextBox("Description (optional)", 400);
        private readonly CheckBox _active = new() { Text = "Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
        private readonly Button _save;

        public DepartmentDialog(Department? editing = null) : base(editing == null ? "Add Department" : "Edit Department", 470, 390)
        {
            _editing = editing;
            _code.ReadOnly = true;
            _code.TabStop = false;
            _code.Text = editing?.DepartmentCode ?? "Auto-generated (DEPT-XXXX)";

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Department Code (Auto)", _code, 400));
            stack.Controls.Add(UiKit.Field("Department Name *", _name, 400));
            stack.Controls.Add(UiKit.Field("Description", _desc, 400));
            stack.Controls.Add(_active);
            Body.Controls.Add(stack);

            if (editing != null)
            {
                _code.Text = editing.DepartmentCode;
                _name.Text = editing.DepartmentName;
                _desc.Text = editing.Description ?? "";
                _active.Checked = editing.IsActive;
            }

            _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                Dialogs.Warn(this, "Department name is required.");
                return;
            }
            _save.Enabled = false;
            try
            {
                var d = new Department { DepartmentCode = _code.Text.Trim(), DepartmentName = _name.Text.Trim(), Description = _desc.Text.Trim(), IsActive = _active.Checked };
                if (_editing == null) await _api.CreateDepartmentAsync(d);
                else await _api.UpdateDepartmentAsync(_editing.DepartmentId, d);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save department.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}

