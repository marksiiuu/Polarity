using System;
using System.Windows.Forms;

namespace Polarity
{
    public partial class ProcurementManagementForm : Form
    {
        public ProcurementManagementForm()
        {
            InitializeComponent();
            if (cboFilter.Items.Count > 0)
                cboFilter.SelectedIndex = 0;
        }

        private void btnLogout_Click(object? sender, EventArgs e)
        {
            Close();
        }
    }
}