using System;
using System.Windows.Forms;

namespace Polarity
{
    public partial class FinancialManagementForm : Form
    {
        public FinancialManagementForm()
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