//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Seal.Helpers;
using Seal.Model;

namespace Seal.Forms
{
    public partial class SecurityEditorForm : Form
    {
        SealSecurity _security;

        public SecurityEditorForm(SealSecurity security)
        {
            Visible = false;
            _security = security;

            InitializeComponent();
            toolStripStatusLabel.Image = null;

            security.InitEditor();
            mainPropertyGrid.ToolbarVisible = false;
            mainPropertyGrid.PropertySort = PropertySort.Categorized;
            mainPropertyGrid.LineColor = SystemColors.ControlLight;
            mainPropertyGrid.PropertyValueChanged += mainPropertyGrid_PropertyValueChanged;
            //The modifications are saved when the form is validated
            PropertyGridHelper.AddResetMenu(mainPropertyGrid, () => { });
            mainPropertyGrid.SelectedObject = _security;

            Text = Repository.SealRootProductName + " Security Editor";

            ShowIcon = true;
            Icon = Properties.Resources.serverManager;
        }

        private void ConfigurationEditorForm_Load(object sender, EventArgs e)
        {
            infoTextBox.Text = @"This editor allows to configure the security used to publish your reports on the Web Server.

Security groups define:
which repository folders are published,
if the user can view reports,
if the user has personal folders,
the report code level (no code, SQL or scripts written in the reports saved by the web users and the AI Agents) and which data sources the AI Tools can access,

The security provider performs the authentication and select the security groups of the user.

Rules applied if a user belongs to several groups:
- Folders: the highest right is used (No right, Execute reports / View files, Execute reports and outputs / View files, Edit schedules / View files, Edit reports / Manage files)
- Personal folder: the highest right is used (No personal folder, Personal folder to execute reports only, Personal folder for files only, Personal folder for reports and files)
- Show folder navigation: true if one group has this flag set to true
- Show empty parent folders: true if one group has this flag set to true
- Folders, Folder Detail and Menu Scripts are executed sequentially sorted by group name

Designer and Tools Security
- Report code level: the highest level of the groups (Metadata only, Metadata and SQL, Metadata, SQL and scripts)
- AI Tools Data Sources: a data source is allowed if it is listed in at least one group (union of all groups); if no group defines any restriction, all data sources are allowed

- Default options (Edit Profile, Culture, Logo, Startup) are taken from the group having the highest weight.
".Replace("\r\n", "\n").Replace("\n", "\r\n"); //TextBox only breaks on CRLF, source may be checked out with LF


            Visible = true;
            //Loose focus of the propertyGrid
            ActiveControl = mainStatusStrip;
        }


        private void cancelToolStripButton_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void okToolStripButton_Click(object sender, EventArgs e)
        {
            var warnings = _security.CheckConsistency();
            if (warnings.Count > 0)
            {
                var message = "The security has the following warnings:\r\n\r\n- " + string.Join("\r\n- ", warnings) + "\r\n\r\nDo you want to save the security anyway ?";
                if (MessageBox.Show(message, "Security Consistency", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        void mainPropertyGrid_PropertyValueChanged(object s, PropertyValueChangedEventArgs e)
        {
            if (e.ChangedItem.PropertyDescriptor.Name == "ProviderName" && _security.UseCustomScript && !string.IsNullOrEmpty(_security.Script))
            {
                var result = MessageBox.Show("The custom script for this security provider will not be valid anymore, the 'Use Custom Script' property will be set to false. Do you want to continue ?", "Warning", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (result == DialogResult.Yes)
                {
                    _security.UseCustomScript = false;
                }
                else
                {
                    _security.ProviderName = e.OldValue.ToString();
                    return;
                }
            }
        }
    }
}
