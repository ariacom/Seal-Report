//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing.Design;
using System.ComponentModel;
using System.Windows.Forms.Design;
using System.Windows.Forms;
using Seal.Model;
using Seal.Helpers;
using Seal.AI;
using ScintillaNET;
using System.Data.OleDb;
using System.Data;
using System.Diagnostics;
using Seal.Renderer;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Seal.Forms
{
    public class TemplateTextEditor : UITypeEditor
    {
        public static object CurrentEntity = null; //Hack to get the current entity

        const string razorPreOutputTemplate = @"@{
    ReportOutput output = Model;
    //Set the flag to cancel the report
    //output.Report.Cancel = true;

    //Set subject or body from report summary
    //output.EmailSubject = output.Report.ExecutionView.GetValue(""report_summary"");
    //output.EmailBody = output.Report.ExecutionView.GetValue(""report_summary"");
}
";

        const string razorPostOutputTemplate = @"@{
    ReportOutput output = Model;
}";

        const string displayNameTemplate = @"@{
    Report report = Model;
    var result = System.IO.Path.GetFileNameWithoutExtension(report.FilePath) + "" "" + DateTime.Now.ToShortDateString();
    //var result = report.ExecutionView.Name;
    //var result = report.GetReportModel(""aModelName"").GetRestrictionByName(""A restriction name"").DisplayValue1;
}
@Raw(result)";

        const string razorGuideTemplate = @"@{
    Report report = Model;
}
<h3>@report.DisplayNameEx</h3>
<p>Please enter the values below and execute the report. Prompted restrictions:</p>
<ul>
@foreach (var restriction in report.ExecutionPromptedRestrictions)
{
    <li>@restriction.DisplayNameElTranslated</li>
}
</ul>";


        const string razorCellScriptTemplate = @"@{
    ResultCell cell = Model;

    ReportElement element = cell.Element;
    ReportModel reportModel = element.Model;
    Report report = reportModel.Report;
    //Script executed to modify a result cell 
    //Note that other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...
    //For performances reason, consider to process your result table in a dedicated Task with an execution step 'Models generated, before rendering' 
	/*
    cell.ContextRow indicates the current row (type = int)
    cell.ContextCol indicates the current column (type = int)
    cell.ContextTable is the current table, summary or data (type = ResultTable)
    cell.ContextPage is the current result page (type = ResultPage), null for SummaryTable
    cell.ContextIsSummaryTable indicates if the current table is the SummaryTable
    cell.ContextIsPageTable indicates if the current table is the PageTable (only Title cells are parsed for PageTable)
    cell.ContextCurrentLine is the current line of the table (type = ResultCell[]), null for SummaryTable
    cell.IsTotal indicates if it is a total cell
    cell.IsTotalTotal indicates if it is a total of total cell
    cell.IsSubTotal indicates if it is a sub-total cell
    cell.IsTitle indicates if it is a title cell
    cell.IsSerie indicates if the cell is used for series, in this case, ContextRow and ContextCol is the common row and col used for the dimension values
	
    cell.DisplayValue (type = string) is the display value
    cell.DoubleValue (type = double?) is the cell value for numeric
    cell.DateTimeValue (type = DateTime? ) is the cell value for date time

	To customize your calculation and cell display, you can assign
	cell.Value (type = object) is the cell value: string, double or DateTime
	cell.FinalValue (type = string) is the final string used for the table cell, can contain HTML tag, 
    e.g. cell.FinalValue = string.Format(""<a href='{0}' target=_blank>{0}</a>"", cell.DisplayValue);
	cell.FinalCssStyle (type = string) is the final CSS style used for the table cell
	cell.FinalCssClass (type = string) is the final CSS classes used for the table cell, could be one or many Bootstrap classes
	*/
}
";

        static readonly Tuple<string, string>[] razorCellScriptSamples =
        {
            new Tuple<string, string>(
                "Simple format",
@"//For performances reason, consider to process your result table in a dedicated Task with an execution step 'Models generated, before rendering' 
    if (cell.IsTitle)
	{
        if (cell.ContextIsSummaryTable) {
    		cell.FinalCssStyle = ""font-weight:bold;"";
	    	cell.FinalCssClass = ""table-warning lead""; 
        }
        else if (cell.ContextIsPageTable) {
    		cell.FinalCssStyle = ""font-weight:bold;"";
	    	cell.FinalCssClass = ""table-info""; 
        }
        else {
    		cell.FinalCssStyle = ""font-weight:bold;"";
	    	cell.FinalCssClass = ""table-primary""; 
        }
	}
    else {
        if (cell.IsSubTotal) {
    		cell.FinalCssClass = ""table-primary text-center"";
        }
        else if (cell.IsTotal) {
    		cell.FinalCssClass = ""table-danger text-center"";
        }
        else {
            cell.FinalCssClass = ""table-success text-right""; //These may be Bootstrap classes: table-active table-success table-info table-warning table-danger etc...
        }
    }
"
                ),
            new Tuple<string, string>(
                "Force alignment",
@"
    cell.FinalCssClass = ""text-left""; //text-center text-right
    cell.FinalCssStyle = ""text-align:left;""; //center right
"
                ),
            new Tuple<string, string>(
                "Change colors of the cells",
@"
    //Assign colors
    var minColor = System.Drawing.ColorTranslator.FromHtml(""#FFFFFF"");
    var maxColor = System.Drawing.ColorTranslator.FromHtml(""#3399FF"");

    double? fraction = null;
    var stats = cell.ContextTable.GetStatistics(element);
    if (stats != null && cell.IsValue && cell.DoubleValue != null) {
        fraction = (stats.Max == stats.Min ? 1 : (cell.DoubleValue.Value - stats.Min) / (stats.Max - stats.Min));
        //or from 0 to Max
        //fraction = (stats.Max == 0 ? 1 : cell.DoubleValue.Value / stats.Max); 
    }
    else if (cell.IsTotalTotal && cell.DoubleValue != null) { //Total of Totals
        fraction = 1;
        //cell.FinalCssStyle = ""background:#DEB887"";
    }
    else if (stats != null && cell.IsTotal && cell.DoubleValue != null) { //Total
        minColor = System.Drawing.ColorTranslator.FromHtml(""#FFF8DC"");
        maxColor = System.Drawing.ColorTranslator.FromHtml(""#F5DEB3"");
        fraction = (stats.TotalMax == stats.TotalMin ? 1 : (cell.DoubleValue.Value - stats.TotalMin) / (stats.TotalMax - stats.TotalMin));
        //or from 0 to Max
        //fraction = (stats.TotalMax == 0 ? 1 : cell.DoubleValue.Value / stats.TotalMax); 
    }
    else if (stats != null && cell.IsSubTotal && cell.DoubleValue != null) { //SubTotal
        minColor = System.Drawing.ColorTranslator.FromHtml(""#ccffcc"");
        maxColor = System.Drawing.ColorTranslator.FromHtml(""#00cc00"");
        fraction = (stats.SubTotalMax == stats.SubTotalMin ? 1 : (cell.DoubleValue.Value - stats.SubTotalMin) / (stats.SubTotalMax - stats.SubTotalMin));
        //or from 0 to Max
        //fraction = (stats.SubTotalMax == 0 ? 1 : cell.DoubleValue.Value / stats.SubTotalMax); 
    }

    if (fraction != null) {
        byte red = (byte)(minColor.R + fraction * (maxColor.R - minColor.R));
        byte green = (byte)(minColor.G + fraction * (maxColor.G - minColor.G));
        byte blue = (byte)(minColor.B + fraction * (maxColor.B - minColor.B));
        string color = string.Format(""#{0:X2}{1:X2}{2:X2}"", red, green, blue);

        //Change the background color      
        cell.FinalCssStyle = $""background:{color}"";
        //Change the text color      
        //cell.FinalCssStyle = $""color:{color}"";
        
        //Add a colored bar from 0 to 100 pixels
        //var width = (int) (fraction*100);
        //cell.FinalValue = $""<div style='display:inline-block'></div><div style='display:inline-block;width:{width}px;background:{color};'><div style='float:right;'><span>{cell.HTMLValue}</span></div></div>"";
    }
"
                ),
            new Tuple<string, string>(
                "Display negative values in red and bold",
@"
    if (cell.DoubleValue < 0)
	{
		cell.FinalCssStyle = ""font-weight:bold;color:red;"";
	}
"
                ),
            new Tuple<string, string>(
                "Hide all cells in the table",
@"
    cell.FinalCssClass = ""d-none"";
    cell.FinalCssStyle = ""display:none;""; 
"
                ),
            new Tuple<string, string>(
                "Calculate a progression",
@"if (cell.IsSerie && cell.ContextRow > 0 && cell.ContextCol == -1)
	{
		//For serie, ContextRow and ContextCol is the common row and col used for the dimension values
		//In this case, we use the values of the Total (column before last)
		var colIndex = cell.ContextCurrentLine.Length - 3;		
		var previousValue = cell.ContextTable[cell.ContextRow-1,colIndex].DoubleValue;
		var currentValue = cell.ContextTable[cell.ContextRow,colIndex].DoubleValue;
		//Calculate the progression
		cell.Value = (currentValue - previousValue)/previousValue;
	}
    else if (cell.ContextRow == cell.ContextTable.RowCount - 1)
	{
		//No progression for last table line (summary or data)
		cell.Value = null;		
	}
	else if (!cell.IsTitle && cell.ContextRow > 0)
	{
        //Normal case for DataTable and SummaryTable
		var previousValue = cell.ContextTable[cell.ContextRow-1,cell.ContextCol-1].DoubleValue;
		var currentValue = cell.ContextTable[cell.ContextRow,cell.ContextCol-1].DoubleValue;
		cell.Value = 100*(currentValue - previousValue)/previousValue;
	}
"
                ),
            new Tuple<string, string>(
                "Calculate a running total",
@"if (cell.IsSerie && cell.ContextRow > 0 && cell.ContextCol == -1)
	{
		//For serie, ContextRow and ContextCol is the common row and col used for the dimension values
		//In this case, we use the values of the Total (column before last)
		var colIndex = cell.ContextCurrentLine.Length - 3;		
		var previousValue = cell.ContextTable[cell.ContextRow-1,colIndex].DoubleValue;
		var currentValue = cell.ContextTable[cell.ContextRow,colIndex].DoubleValue;
		//Calculate the running total
		cell.Value = currentValue + (previousValue != null ? previousValue : 0);
	}
    else if (cell.ContextRow == cell.ContextTable.RowCount - 1)
	{
		//No running totals for last table line (summary or data)
		cell.Value = null;		
	}
	else if (!cell.IsSerie && !cell.IsTitle && cell.ContextRow > 0)
	{
        //Normal case for DataTable and SummaryTable
		var previousValue = cell.ContextTable[cell.ContextRow-1,cell.ContextCol].DoubleValue;
		var currentValue = cell.ContextTable[cell.ContextRow,cell.ContextCol].DoubleValue;
		//Calculate the running total
		cell.Value = currentValue + (previousValue != null ? previousValue : 0);
    }	
"
                ),
            new Tuple<string, string>(
                "Add Hyperlink, Report Execution or File Download navigation",
@"cell.AddNavigationHyperLink(""https://www.google.com"", report.TranslateRepository(""GeneralText"",""CellScript"",""Visit"") + "" Google"");
    cell.AddNavigationHyperLink(cell.Value.ToString(), cell.DisplayValue);

    //File download: this requires an implementation in the 'Navigation Script' of the Cell
    if (!string.IsNullOrEmpty(cell.DisplayValue)) {
        cell.AddNavigationFileDownload(""Download "" + cell.DisplayValue);
        //An optional tag value (second parameter) can be set to identify the link in the 'Navigation Script', here we set ""2"" in NavigationLink.Tag
        cell.AddNavigationFileDownload(""Download 2 "" + cell.DisplayValue, ""2"");
    }

    //Report Execution in a new browser tab
    cell.AddNavigationReportExecution(""\\Search - Orders.srex"", ""View Orders"");

    //Report Execution in the navigation context
    cell.AddNavigationReportNavigation(""\\Search - Orders.srex"", ""View Orders"", ""Navigation"");
"
                ),
           new Tuple<string, string>(
                "Display a list of enum values separated by a comma",
@"if (!cell.IsTitle && cell.Value != null)
    {
        var newVal = """";
        foreach (var v in cell.Value.ToString().Split(',')) {
            if (!string.IsNullOrEmpty(newVal)) {
                newVal += "","";
            }
            var enumValue = element.MetaEnumValuesEL.FirstOrDefault(i => i.Id == v);
            newVal += (enumValue == null ? v : enumValue.DisplayValue);
        }
        cell.Value = newVal;
    }
"
                ),
             new Tuple<string, string>(
                "Display the cell context",
@"cell.FinalValue = string.Format(""Row={0} Col={1} Title={2} Summary={3}"", cell.ContextRow, cell.ContextCol, cell.IsTitle, cell.ContextIsSummaryTable);
"
                ),
        };

        const string razorTwoFAGenerationScriptTemplate = @"@using Twilio
@using Twilio.Rest.Api.V2010.Account
@{
    SecurityUser user = Model;

    //Generate the security code
    Random rnd = new Random();
    user.SecurityCode = rnd.Next(100000, 1000000).ToString();
    user.SecurityCodeGeneration = DateTime.Now;     

    var message = user.Security.Repository.TranslateReport(""Please find your authentication code"");

    bool sendByEmail = true, sendBySMS = false;

    //Send it by email
    if (sendByEmail) {
        var from = """"; //Default of the device will be used
        var to = user.Login?.Email; //Destination email: could be get from database, LDAP, etc.
        //to = ""email@company.com""
        if (string.IsNullOrEmpty(to)) {
            throw new Exception($""No Email Address for the user {user.WebUserName}."");  
        }
        
        var subject = ""Seal Report"";
        var body = $""{message}: <br><b>{user.SecurityCode}</b>"";
        var isHtml = true;
        
        if (!user.Security.Repository.SendNotificationEmail(from, to, subject, isHtml, body)) {
            throw new Exception(""Unable to send email. Check that an Email Device is defined for notification. Restart the 'Server Manager' after changing the configuration.""); 
        }

        //Message
        user.SecurityCodeMessage = user.Security.Repository.TranslateReport(""A security code has been sent by Email at"")  + $"": {Helper.MaskEmail(to)}"";
    }
    
    //Send it by SMS using Twilio
    if (sendBySMS) {
        var from = ""+1111111""; //My Twilio phone number
        var to = user.Login?.Phone; //Destination phone: could be get from database, LDAP, etc.
        //to = ""+411111111""
        if (string.IsNullOrEmpty(to)) {
            throw new Exception($""No Phone number for the user {user.WebUserName}.""); 
        }
 
        // Find your Account SID and Auth Token at twilio.com/console
        TwilioClient.Init(""<Account SID>"" /*SID*/, ""<Account Token>"" /*Token*/);

        MessageResource.Create(
            body: $""{message}: {user.SecurityCode}"",
            from: new Twilio.Types.PhoneNumber(from),
            to: new Twilio.Types.PhoneNumber(to)
        );    
        
        //Message        
        user.SecurityCodeMessage = user.Security.Repository.TranslateReport(""A security code has been sent by SMS at"")  + $"": {Helper.MaskPhoneNumber(to)}"";
    }
}

";

        //Default implementation shared with the runtime (used when the script is empty)
        const string razorTwoFACheckScriptTemplate = SealSecurity.DefaultTwoFACheckScript;

        //Default implementations are shared with the runtime (used when the script is empty)
        const string razorResetPasswordScriptTemplate = SealSecurity.DefaultResetPasswordScript;

        const string razorResetPasswordScript2Template = SealSecurity.DefaultResetPasswordScript2;
        const string razorScheduleCheckScriptTemplate = @"@{
    ScheduleCheck check = Model;
    //check.Report, check.Schedule (null when the AI tool checks a new schedule), check.Moment, check.User (null for a schedule of a report), check.IsNew
    //Set check.Refusal to refuse: the schedule is not saved, or the execution is skipped and the schedule stays enabled
    //Moment New (new web schedule in the Web Report Server): change the default values of check.Schedule and set check.LinkLabel, the refusal is ignored
    //if (check.Moment == ScheduleCheckMoment.New) { check.Schedule.Output.CancelIfNoRecords = true; check.LinkLabel = ""Create an alert...""; return; }
}
";
        const string razorUploadCheckScriptTemplate = @"@using System.IO
@{
    UploadCheck check = Model;
    //check.User, check.FolderPath (repository path of the folder, e.g. \Reports\Files), check.FilePath (file to write), check.FileName, check.Size (bytes), check.Header (first bytes)
    //Set check.Refusal to refuse the file: nothing is written and the message is shown
    //var extension = Path.GetExtension(check.FileName).ToLowerInvariant();
    //if (extension != "".csv"" && extension != "".xlsx"") { check.Refusal = ""Only CSV and XLSX files are accepted.""; return; }
    //if (check.Size > 50 * 1024 * 1024) { check.Refusal = ""The file is larger than 50 MB.""; return; }
}
";
        const string razorFeedbackScriptTemplate = @"@using System.IO
@{
    ReportFeedback feedback = Model;
    //Values typed: feedback.Kind (Data, Presentation, Understanding, Usefulness, Other, Proposal), feedback.Origin (Web, or AI / MCP for the AI tool feedback_send: no execution, feedback.Report is null for a proposal), feedback.Text, feedback.ExpectedValue, feedback.SourceUrl, feedback.Email, feedback.Rating
    //Element commented (optional): feedback.ViewId, feedback.ViewName, feedback.TargetLabel, feedback.TargetValue, feedback.RowLabel
    //Context: feedback.Report, feedback.ReportPath, feedback.ReportName, feedback.Restrictions, feedback.RowCount, feedback.ExecutionDate, feedback.User (User.IsGuest), feedback.Culture, feedback.ClientAddress, feedback.ClientApplication
    //Versions: feedback.ReportModification (date of the report file), feedback.ReportHash (hash of its content), feedback.ApplicationVersion (Seal Report)
    //Set feedback.Refusal to refuse the feedback (message shown), feedback.Reply to change the message shown when accepted, feedback.FeedbackId to keep an identifier
    //The feedback is audited (event type ReportFeedback) without the text typed

    //Sample: append the feedback to a monthly file in the Logs folder of the repository
    var line = string.Join(""\t"", new string[] { feedback.Date.ToString(""s""), feedback.Kind.ToString(), feedback.ReportPath, feedback.ReportHash, feedback.ApplicationVersion, feedback.Restrictions, feedback.ViewName, feedback.TargetLabel, feedback.RowLabel, feedback.TargetValue, feedback.ExpectedValue, feedback.SourceUrl, feedback.User?.Name, feedback.Email, feedback.Text }.Select(i => (i ?? """").Replace(""\t"", "" "").Replace(""\r"", "" "").Replace(""\n"", "" "")));
    var path = Path.Combine(feedback.Security.Repository.LogsFolder, $""feedback_{DateTime.Now:yyyy_MM}.txt"");
    lock (typeof(ReportFeedback)) { File.AppendAllText(path, line + ""\r\n""); }

    //Sample: insert the feedback in a table of a data source
    //var connection = feedback.Security.Repository.Sources.First(i => i.Name == ""My Source"").Connection;
    //var helper = new TaskDatabaseHelper();
    //helper.ExecuteNonQuery(connection, $""insert into feedback(kind, report_path, text) values({Helper.QuoteSingle(feedback.Kind.ToString())}, {Helper.QuoteSingle(feedback.ReportPath)}, {Helper.QuoteSingle(feedback.Text)})"");
}
";
        const string razorChangePasswordScriptTemplate = @"@{
    SecurityUser user = Model;
    var repository = user.Security.Repository;
    var security = user.Security;

    //Implementation using Logins defined in the security (the current password is already checked)
    //For a user authenticated by the Security Provider (user.Login is null), check the current password given in user.WebCurrentPassword
    if (!Helper.IsPasswordComplex(user.WebPassword)) throw new Exception(repository.TranslateWeb(""Your password must contain at least 8 characters, including at least one uppercase letter, one number, and one special character (e.g., !@#$%^&*).""));
    if (user.Login == null) throw new Exception(""No Login found."");

    user.Login.HashedPassword = user.WebPassword;
    security.SaveToFile();

    if (!string.IsNullOrEmpty(user.Login.Email))
    {
        var message = repository.TranslateWeb(""Your password has been changed."") + $"" ({user.Login.Id})"";
        var from = """"; //Default of the device will be used
        var to = user.Login.Email;
        var subject = repository.TranslateWeb(""Seal Report Password Change"");
        var body = $""{message}<br>"";
        if (!repository.SendNotificationEmail(from, to, subject, true, body)) Audit.LogEventAudit(AuditType.EventError, ""Unable to send email for Change Password."");
    }
}
";


        const string razorTableDefaultTemplate = @"@using System.Data
@{
    MetaTable metaTable = Model;
}
";


        const string razorTableDefinitionScriptTemplate = @"@using System.Data
@{
    MetaTable metaTable = Model;
	ReportExecutionLog log = metaTable;
    ReportModel reportModel = metaTable.NoSQLModel;
    Report report = (reportModel != null ? reportModel.Report : null);
    List<ReportRestriction> restrictions = (reportModel != null ? reportModel.Restrictions : null);

    //Script executed to define the result table columns that will be loaded by the 'Load Script'
    //NOTE 1: Other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...
    //NOTE 2: This script can also insert values in the table, in this case the 'Default Load Script' must remain empty/blank.
    metaTable.NoSQLTable = new DataTable();
    metaTable.NoSQLTable.Columns.Add(new DataColumn(""numberCol"", typeof(int)));
    metaTable.NoSQLTable.Columns.Add(new DataColumn(""stringCol"", typeof(string)));
    metaTable.NoSQLTable.Columns.Add(new DataColumn(""dateCol"", typeof(DateTime)));

    //OR for a full table load ('Default Load Script' is not necessary)
    //metaTable.NoSQLTable = ExcelHelper.LoadDataTableFromExcel(
    //    System.IO.Path.Combine(Repository.Instance.RepositoryPath, ""Databases"" + System.IO.Path.DirectorySeparatorChar + ""databank.worldbank.org_health_population.xlsx""),
    //    ""Data""  //Tab name in Excel
    //);

    log.LogMessage(""{0} column(s) defined"", metaTable.NoSQLTable.Columns.Count);
}
";

        const string razorMongoStagesScriptTemplate = @"@using System.Data
@{
    MetaTable metaTable = Model;
}
";

        const string razorTableLoadScriptTemplate = @"@using System.Data
@{
    MetaTable metaTable = Model;
	ReportExecutionLog log = metaTable;
    ReportModel reportModel = metaTable.NoSQLModel;
    Report report = (reportModel != null ? reportModel.Report : null);
    List<ReportRestriction> restrictions = (reportModel != null ? reportModel.Restrictions : null);

    //Default Script executed to fill the model result table from a non SQL source (if the model 'Load script' is empty)
    //Insert values in the table, values must match the table columns defined in 'Definition Script'
    //NOTE 1: Other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...
    //NOTE 2: This script should remain empty/blank if the 'Definition Script' insert the data in the table.
    log.LogMessage(""Adding table rows with the default table 'Load Script'..."");
    metaTable.NoSQLTable.Rows.Add(123, ""a string value"", DateTime.Now);
    metaTable.NoSQLTable.Rows.Add(124, ""another string value"", DateTime.Now);
    log.LogMessage(""{0} record(s) loaded"", metaTable.NoSQLTable.Rows.Count);
}
";

        const string razorModelLoadScriptTemplate = @"@using System.Data
@{
    ReportModel model = Model;
    DataTable table = model.ResultTable;
	ReportExecutionLog log = model.Report;

    //Script executed to modify the model result table after it has been loaded from the database
    //Modify values in the current result table, rows can also be added and deleted
    //Note that other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...

    //Table columns definition
    foreach (DataColumn col in table.Columns) {
        log.LogMessage(""Column Name:{0}, Type:{1}"", col.ColumnName, col.DataType);
    }

    log.LogMessage(""Modifying table with the model 'Post Load Script'..."");
    foreach (DataRow row in table.Rows)
    {
        /* e.g. Change the values of the column displaying the City element
		ReportElement element = model.GetRestrictionByName(""City"");
		if (element != null && !row.IsNull(element.SQLColumnName)) {
			row[element.SQLColumnName] = string.Format(""New value for '{0}'"", row[element.SQLColumnName]);
		}
        */
    }
}
";

        const string razorModelLoadScriptTemplateNoSQL = @"@using System.Data
@{
    ReportModel model = Model;
    DataTable table = model.ResultTable;
	ReportExecutionLog log = model.Report;

    //Script executed to fill the model result table from a non SQL source
    //Insert values in the table, values must match the table columns defined in the source table 'Definition Script'
    //Note that other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...
    log.LogMessage(""Adding table rows with the model 'Load Script'..."");
    table.Rows.Add(123, ""a string value"", DateTime.Now);
    table.Rows.Add(124, ""another string value"", DateTime.Now);
    log.LogMessage(""{0} record(s) loaded"", table.Rows.Count);
}
";

        const string razorModelPreLoadScriptTemplateNoSQL = @"@using System.Data
@{
    ReportModel model = Model;
	ReportExecutionLog log = model.Report;
    List<ReportElement> elements = model.Elements;
    List<ReportRestriction> restrictions = model.Restrictions;

    //Script executed before the model result table is loaded from the database
    //You can change the model restrictions or elements before the load of the table
    //Note that other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...
    log.LogMessage(""Processing the model 'Pre load script'"");
    //restrictions[0].Value1 = ""1994""; 
    //restrictions[0].Date1 = DateTime.Now.AddYears(-20);
    //model.GetRestrictionByName(""Order Year"").Value1 = ""2015"";
    //model.GetRestrictionByName(""Order Date"").Date1 = model.GetRestrictionByName(""Required Date"").Date1; 
    //model.GetRestrictionByName(""Category"").EnumValues.Add(""beverages""); 
}
";

        const string scriptEnumTemplate = @"@{
    MetaEnum enumList = Model;
    ReportSource source = enumList.Source as ReportSource;
    Report report = source?.Report;

    enumList.Values.Clear();
    //Add enum values
    enumList.Values.Add(new MetaEV() {Id=""id1""});
    enumList.Values.Add(new MetaEV() {Id=""id2"", Val=""Display2"", ValR=""Display Restriction2"", Css=""color:red"", Class=""""});
    enumList.Values.Add(new MetaEV() {Id=""id3"", Val=""Display4 "" + DateTime.Now.ToString(), ValR=""Display Restriction4 "" + DateTime.Now.ToString(), Css="""", Class=""text-info""});
}
";

        const string scriptDisplayEnumTemplate = @"@{
    MetaEnum enumList = Model;
    ReportSource source = enumList.Source as ReportSource;
    Report report = source?.Report;

    //NewValues is the list of values available
    enumList.NewValues.Clear();

    //The Script may contain the filter tag by using the keyword '{EnumFilter}' to build the enum with filters got from the user.
    //The script may contain dependencies with other enum values got from the user by using the keyword {EnumValues_<Name>} where <Name> is the name of the other enumerated list.
    //The keyword is replaced by the values checked only, the operator chosen for the other restriction is not taken into account.
    string filter = {EnumFilter};
    List<string> enumValuesCountry = {EnumValues_Country};

    //Add enum values
    enumList.NewValues.Add(new MetaEV() {Id=""id1""});
    enumList.NewValues.Add(new MetaEV() {Id=""id2"", Val=""Display2"", ValR=""Display Restriction2"", Css=""color:red"", Class=""""});
    enumList.NewValues.Add(new MetaEV() {Id=""id3"", Val=""Display4 "" + DateTime.Now.ToString(), ValR=""Display Restriction4 "" + DateTime.Now.ToString(), Css="""", Class=""text-info""});
}
";

        const string razorModelFinalScriptTemplate = @"@using System.Data
@{
    ReportModel model = Model;
 	ReportExecutionLog log = model.Report;

    //Final script executed to modify the model result tables after their generations
    //Note that other assemblies can be used by saving the .dll in the Repository 'Assemblies' sub-folder...
    log.LogMessage(""Modifying result values with the 'Final Script'..."");
    ResultTable summaryTable = model.SummaryTable;
    foreach (ResultPage page in model.Pages)
    {
        ResultTable dataTable = page.DataTable;
    	ResultTable pageTable = page.PageTable;

        /* e.g to change the last line of the Data Tables
        dataTable[dataTable.RowCount - 1, 0].Value = ""Maximum"";
		for (int i=0;i< dataTable.ColumnCount; i++)
	    {
		    string cssclass = ""table-danger"" + (i > 0 ? "" text-right"" : """");
		    dataTable[dataTable.Lines.Count - 1, i].FinalCssClass = cssclass;
	    }
        */
    }

}
";

        const string razorModelCellNavigationScriptTemplate = @"@using System.Data
@using System.IO
@{
    NavigationLink link = Model;
    ResultCell cell = link.Cell;
    ReportModel model = cell.ContextModel;

    //Script executed for a cell navigation...
    
    //link.ScriptResult must contain the final file path to be downloaded

    //Sample 1 to return a file from a disk path
    //We assume here that path is in the first column of the model (the column can be hidden using 'Options: Columns to hide' in the Data Table View)
    var pathCell = link.Cell.ContextCurrentLine[0];
    //pathCell = link.Cell.ContextCurrentLine.FirstOrDefault(i => i.Element.ColumnName.StartsWith(""col_name""));
    link.ScriptResult = pathCell.Value.ToString();
    //Or in the link tag set in the Cell script
    link.ScriptResult = link.Tag;


    //Sample 2 to return a file contained in a blob (to be adapted)
    var helper = new TaskDatabaseHelper();
    var command = helper.GetDbCommand(model.Connection.GetOpenConnection());

    //We assume here that the id is in the first column of the model
    var blobIdCell = link.Cell.ContextCurrentLine[0];
    //blobIdCell = link.Cell.ContextCurrentLine.FirstOrDefault(i => i.Element.ColumnName.StartsWith(""col_name""));
    var blobId = blobIdCell.Value;
    command.CommandText = string.Format(""select blob_value from blob_table where blob_id = {0}"", blobId);
    using (var reader = command.ExecuteReader())
    {
        if (reader.Read())
        {
            var blobName = link.Cell.Value.ToString(); //Name of the file containing the extension
            link.ScriptResult = FileHelper.GetTempUniqueFileName(blobName);
            File.WriteAllBytes(link.ScriptResult, (byte[]) reader[""blob_value""]);
        }
    }

    //The script will be executed for cell having the following initialization in a 'Cell script': 
    //cell.AddNavigationFileDownload(""Download"" + cell.DisplayValue);
}
";

        const string razorModelReportNavigationScriptTemplate = @"@{
    NavigationLink link = Model;
    Report report = link.Report;

    //Script executed for a report navigation...
    //The report navigation is called from a link got from:
    //report.GetReportNavigationScriptLink(string text = ""download"", string linkTag = """") to get a custom result (saved in link.ScriptResult)
    //
    //report.GetReportNavigationScriptLink(string text = ""html"", string linkTag = """") to get a file to download (final file path saved in link.ScriptResult)
    
    if (link.Text == ""download"") {
        //Sample 1 to return a file from a disk path
        link.ScriptResult = ""C:\\temp\\aFile.pdf"";
        //Or in the link tag set in the Cell script
        link.ScriptResult = link.Tag;
    }
    else if (link.Text == ""html"") {
        //Sample 2 to return a custom html
        link.ScriptResult = string.Format(""<b> This is a custom HTML built in the 'Report Navigation Script' from the server at {0}.</b><hr>"", DateTime.Now);

        //or save NavigationLink object in a Tag and use it in a Task if the report is executed again
        //report.Tag = link;
    }

    //Parsing the link parameters or the HttpRequest
    var parameters = ""Parameters and Request:\r\n"";
    if (link.Parameters != null) {
        foreach (var k in  link.Parameters.AllKeys) {
            parameters += string.Format(""Parameter {0}={1}\r\n"", k, link.Parameters[k]);
        }
    }
    
    if (link.Request != null) {
        foreach (var k in  link.Request.Form.Keys) {
            parameters += string.Format(""Form {0}={1}\r\n"", k, link.Request.Form[k]);
        }
        parameters += string.Format(""{0} File(s)\r\n"", link.Request.Form.Files.Count);
    }

    //Check implementations in the sample reports '505-Navigation - Custom buttons and report execution' and '506-Navigation - File and  fields Upload'
}
";
        const string razorInitScriptTemplate = @"@{
    Report report = Model;
	ReportExecutionLog log = report;

    //Script executed when the report is initialized
    log.LogMessage(""Executing Init Script"");
    //report.GetReportModel(""aModelName"").Restrictions[0].Value1 = ""1994""; 
    //report.GetReportModel(""aModelName"").Restrictions[0].Date1 = DateTime.Now.AddYears(-20);
    //report.GetReportModel(""aModelName"").GetRestrictionByName(""Order Year"").Value1 = ""2015"";
    //report.GetReportModel(""aModelName"").GetRestrictionByName(""Category"").EnumValues.Add(""1"");

    //report.DisplayName = System.IO.Path.GetFileNameWithoutExtension(report.FilePath) + ""-"" + DateTime.Now.ToShortDateString();

    //Get the restriction from the column name
    //var restr = report.GetReportModel(""aModelName"").Restrictions.FirstOrDefault(i =>  i.MetaColumn.Name == ""Products.CategoryID"");

    /*Remove a given restriction from all models if the user belongs to a group
    if (report.SecurityContext != null && report.SecurityContext.BelongsToGroup(""aGroupName"")) {
        foreach (var model in report.Models) {
            var restrictions = model.Restrictions.Where(i =>  i.MetaColumn.Name == ""Products.CategoryID"");
            foreach (var restriction in restrictions) {
                model.Restriction = model.Restriction.Replace(""[""+ restriction.GUID + ""]"", ""1=1"");
            }
            model.Restrictions.RemoveAll(i => restrictions.Contains(i));
        }
    }
    */

    /*Change enum values for a given user
    if (report.SecurityContext != null) {
        var anEnum = report.Sources.First(i => i.Name==""A source name"").MetaData.Enums.First(i => i.Name == ""A enum name"");
        anEnum.Values.Clear();
        if (report.SecurityContext.Name == ""A name"" || report.SecurityContext.BelongsToGroup(""aGroup"")) {
            anEnum.Values.Add(new MetaEV() {Id=""1"", Val = ""1 Val""});
        }
        //Or change the SQL
        anEnum.Sql = $""select id, name from aTable where aColumn = {Helper.QuoteSingle(report.SecurityContext.Name)}"";
        anEnum.RefreshEnum();
    }*/

    //Change view parameter to display the information Tab
    //report.ExecutionView.SetParameter(""information_mode"",""enabledshown"");
}
";

        const string razorConfigurationReportCreationScriptTemplate = @"@{
    Report report = Model;

    //Script executed when the report is created
    
    //Remove the default CSV view
    //if (report.Views.Count > 1) {
	//   report.Views.Remove(report.Views[1]);
    //}
   
    //Change view parameter to display the information Tab
	//report.ExecutionView.InitParameters(false);
    //report.ExecutionView.SetParameter(""information_mode"",""enabledshown"");
	//}	
}
";

        const string razorConfigurationRepositoryTranslationsScriptTemplate = @"@{
    Repository repository = Model;

    //take the connection from a given source
    var source = repository.Sources.FirstOrDefault(i => i.Name.StartsWith(""Audit""));  
    if (source != null) {
       var helper = new TaskDatabaseHelper();
       //execute a Select to load the repository translations
       var sql = ""select 'Element' Context, 'Orders/Shipping.Ship City' Instance, 'Ship City' Reference, 'Ship City2' en, 'Ville de livraison2' fr union select 'Element','*','Order Year', 'Order Year2','Année de la commande2'""; 
       var dt = helper.LoadDataTable(source.Connection, sql);
       repository.LoadRepositoryTranslationsFromDataTable(dt);
    }
}
";
        const string foldersScriptTemplate = @"@{
    SecurityUser user = Model;
    //Full documentation at https://sealreport.org/Help/Index.html
    //user.ScriptNumber is a number incremented if several scripts are executed
    
    //Sample to define folders
    user.Folders.Clear();
    user.Folders.Add(new SWIFolder() { path = @""\Samples"", name = ""New Samples"", right = 4, sql = true, manage = 0, expand = true });
    user.Folders.Add(new SWIFolder() { path = @""\"", name = ""Root"", right = 4, sql = true, manage = 0, expand = true });

    SWIFolder sampleFolder = user.AllFolders.FirstOrDefault(i => i.path ==  @""\Samples"");
    if (sampleFolder != null) {
        //Sample to add a subfolder
        sampleFolder.folders.Add(new SWIFolder() { path = @""\System"", name = ""System in a sub-folder"", right = 4, sql = false, manage = 0});
        
        //Sample to modify a folder
        sampleFolder.name = ""New Samples 2""; 
        sampleFolder.manage = 1; 
        sampleFolder.right = 4;
        sampleFolder.sql = false;

        //Sample to remove a folder
        //sampleFolder.folders.RemoveAll(i => i.path == @""\System"");
    }
}
";

        const string folderDetailScriptTemplate = @"@{
    SecurityUser user = Model;
    //Full documentation at https://sealreport.org/Help/Index.html
    //user.ScriptNumber is a number incremented if several scripts are executed

    if (user.FolderDetail.folder.path == @""\Samples"") {
        //Filter reports
        user.FolderDetail.files.RemoveAll(i => !i.name.Contains(""Charts"")); 
        
        //Sample to change a report 
        SWIFile file = user.FolderDetail.files.FirstOrDefault(i => i.name == ""04-Charts Gallery - Basics"");
        if (file != null) {
            file.name = ""04-Charts Gallery - Basics NEW"";
            file.right = 1;
        }
    }
    
    if (user.FolderDetail.folder.path == @""\"") {
        //Sample to add a report 
        user.FolderDetail.files.Add(new SWIFile() { path=@""\Samples\04-Charts Gallery - Basics.srex"", name=""Charts from Root"", last="""", isreport=true, right=1}); 
    }
 }
";

        const string menuScriptTemplate = @"@{
    SecurityUser user = Model;
    //Full documentation at https://sealreport.org/Help/Index.html
    //user.ScriptNumber is a number incremented if several scripts are executed

    //Sample to define a menu
    var reports = user.WebMenu.reports;
    reports.Clear();
    var item = new SWIMenuItem() { path = @""\Samples\04-Charts Gallery - Basics.srex"", viewGUID = null, outputGUID = null, name = ""View Charts"" };
    
    //extra classes for the menu item
    //item.classes = ""disabled"";

    reports.Add(item);
    // subMenu
    var subMenu = new SWIMenuItem() { name = ""A SubMenu"" };
    //subMenu.classes = ""disabled text-bg-danger"";
    subMenu.items.Add(new SWIMenuItem() { path = @""\Search - Orders.srex"", viewGUID = null, outputGUID = null, name = ""Search"" });
    reports.Add(subMenu);
    
    //e.g. to clear recent reports
    //user.WebMenu.recentreports.Clear();
}
";

        const string razorSourceInitScriptTemplate = @"@using System.Data
@{
    MetaSource source = Model;
	ReportExecutionLog log = null;
    Report report = null;
    if (source is ReportSource) {
        log = ((ReportSource) source).Report;
        report = ((ReportSource) source).Report;
    }

    //Script executed when the report is initialized at execution
    if (log != null) {
        log.LogMessage(""Executing 'Init Script' for source: "" + source.Name +"" ..."");

        //...
    }
}
";

        const string razorConfigurationWebMainAdditionalScriptTemplate = @"@{
   WebMainModel model = Model;
   var repository = model.Repository;
   
   //Sample to display an information panel in the web interface
   var infoDate = DateTime.Now.ToShortDateString() + "" "" + DateTime.Now.ToShortTimeString();
   var infoText = repository.RepositoryTranslate(""GeneralText"",""*"", ""Data loaded successfully"").Replace(""'"",""\\'"");
   var infoTitle =repository.RepositoryTranslate(""GeneralText"", ""*"", ""Click to reload"").Replace(""'"",""\\'"");
   var infoIcon = ""fa-check""; //fa-check, fa-minus, fa-xmark, fa-circle-check, fa-circle-xmark
   var infoColor = ""success""; //success, warning, danger, info
   var infoWebName = repository.Configuration.WebApplicationName;

    var js = $@""
<script>
$('<div>', {{ 
        id: 'info-span', 
        class: 'text-center btn btn-{infoColor} btn-lg',
        title: '{infoTitle}'
    }})
    .append('{infoDate}')
    .append(""""<span class='fa {infoIcon}' style='padding:0px 5px' aria-hidden='true'></span>"""")
    .append('{infoText}')
    .insertAfter('#nav_badge');
    
    $('#info-span').unbind('click').on('click', function () {{
        window.location.href = '{infoWebName}';
    }});
</script>
    "";
    
    var style = @""
<style>
#info-span {
    display: inline-block;
    margin-left: 8px; 
    margin-top: 12px; 
    cursor: default;
    font-size: 12px;
    padding: 5px 5px;
}
</style>
    "";
}
@Raw(js)
@Raw(style)
";

        const string razorConfigurationWebSessionInitScriptTemplate = @"@{
    WebMainModel model = Model;

    //Script executed when the a Web Server Session is started

    //e.g. to change Web Product Name with the name of the host
    model.Repository.Configuration.WebProductName = model.Request.Host.Host;
    //e.g. to add a CSS file based on the name of the host
    if (!model.Repository.Configuration.CssFiles.Contains(model.Request.Host.Host+"".css"")) {
        model.Repository.Configuration.CssFiles += ""\r\n"" + model.Request.Host.Host+"".css"";
    }
}
";

        const string razorConfigurationInitScriptTemplate = @"@using System.Data
@{
    Report report = Model;

    //Script executed when the report is initialized at execution

    report.LogMessage(""Executing configuration 'Init Script'"");

    // e.g. to change default css style and class of the data tables generation
    //ResultCell.DefaultCellCssClass = ""table-info"";
    //ResultCell.DefaultCellCssStyle = ""color:blue;"";
    //ResultCell.DefaultNumericTitleCssClass = ""table-danger text-right"";
    //ResultCell.DefaultDateTimeTitleCssStyle = ""font-size:20px;color:blue;"";
    //ResultCell.DefaultNumericCellCssClass = ""text-right"";

    // e.g. to change the Thousand Separator or the Decimal Separator
    //report.ExecutionView.CultureInfo.NumberFormat.NumberGroupSeparator = ""'"";
    //report.ExecutionView.CultureInfo.NumberFormat.NumberDecimalSeparator = ""."";

    //e.g. to change a parameter in the default view
    //report.ExecutionView.SetParameter(Parameter.EnableResultsMenuParameter, false);
}
";

        const string razorAIToolExecutionScriptTemplate = @"@using System.Text.Json
@using System.Text
@using Seal.Model
@using Seal.Helpers
@using Seal.AI
@{
    AIToolConfiguration tool = Model;
    var args = JsonDocument.Parse(tool.CurrentToolCall.Arguments).RootElement;

    // TODO: implement the tool logic here.
    // Resolve the data source (uses ExecSource name if set, otherwise the default source):
    //   var source = tool.GetExecSource();
    //   var connection = source.GetOpenConnection();
    // Read an argument:
    //   var myParam = args.GetProperty(""paramName"").GetString();
    // Assign the result to tool.ExecResult – it is sent back to the AI model:
    tool.ExecResult = ""result"";
}
";

        const string razorAIAgentPromptScriptTemplate = @"@using Seal.Model
@using Seal.AI
@{
    AIAgent agent = Model;
    SecurityUser user = agent.SecurityContext; //null for a caller without user (task, scheduler)
    if (user == null) { return; }
}
## Context of the current user
- Name: @user.Name
@* The text rendered here is appended to the system prompt before each chat turn. *@
";

        const string razorAIAgentSamplePromptsScriptTemplate = @"@using System.Linq
@using Seal.Model
@using Seal.AI
@{
    AIAgent agent = Model;
    SecurityUser user = agent.SecurityContext; //null for a caller without user
    //One sample prompt per line (blank lines and lines starting with # are ignored).
    //Nothing rendered: the prompts of the Sample Prompts File are used.
    var prompts = agent.Configuration.GetSamplePrompts();
    if (user != null) prompts.Insert(0, ""What can I do with my data, "" + user.Name + ""?"");
}
@Raw(string.Join(""\r\n"", prompts))
";

        //Sample proposed in the editor for the 'Razor Forbidden Tokens' configuration property: the active built-in deny-list plus
        //commented suggestions the admin can enable by removing the leading //. Lines starting with // are ignored at runtime.
        static readonly string razorForbiddenTokensSample =
            "// One forbidden substring per line (case-insensitive). Lines starting with // are ignored.\r\n" +
            "// A Razor script containing any of these substrings is rejected before compilation.\r\n" +
            "// Leave this list unchanged to use the built-in defaults below.\r\n" +
            "\r\n" +
            "// --- Built-in default deny-list (active) ---\r\n" +
            string.Join("\r\n", DefaultScriptValidator.DefaultForbiddenTokens) + "\r\n" +
            "\r\n" +
            "// --- More suggestions (remove the // to enable) ---\r\n" +
            "// System.IO.File\r\n" +
            "// System.IO.Directory\r\n" +
            "// System.IO.Path\r\n" +
            "// System.Net.WebClient\r\n" +
            "// System.Net.Http\r\n" +
            "// System.Net.Sockets\r\n" +
            "// System.Reflection\r\n" +
            "// AppDomain\r\n" +
            "// Activator.CreateInstance\r\n" +
            "// System.Runtime.Loader\r\n" +
            "// Microsoft.CSharp\r\n" +
            "// CSharpCodeProvider\r\n" +
            "// System.Management\r\n" +
            "// Environment.SetEnvironmentVariable\r\n" +
            "// cmd.exe\r\n" +
            "// powershell";

        static readonly Tuple<string, string>[] tasksSamples =
        {
            new Tuple<string, string>(
                "Copy date input values to all date restrictions in the report",
@"ReportTask task = Model;
    Report report = task.Report;
    //Take the first input value that has been defined in the report
    var inputValue = report.InputValues[0];
    if (inputValue.Date1 == DateTime.MinValue) {
        inputValue.Date1 = DateTime.Now;
    }

    foreach (var model in report.Models) {
        foreach (var restriction in model.Restrictions.Where(i => i.IsDateTime /* i.SQLColumn == ""Orders.OrderDate"" */)) {
            restriction.Operator = Operator.Between;
            restriction.Date1Keyword = """";
            restriction.Date2Keyword = """";
            restriction.Date1 = inputValue.Date1.AddYears(-1);
            restriction.Date2 = inputValue.Date1;
        }
        foreach (var restriction in model.CommonRestrictions.Where(i => i.Name == ""Common_Value_Name"")) {
            restriction.TypeRe = ColumnType.DateTime;
            restriction.Date1 = inputValue.Date1;
        }
    }
"
                ),
            new Tuple<string, string>(
                "Check and validate restrictions",
@"ReportTask task = Model;
    Report report = task.Report;
    //check that at least a prompted restriction is set
    report.CheckOnePromptedValue();

    //or check that all prompted restrictions are set
    report.CheckAllPromptedValues();

    //or perform your own validation
    var restr = report.ExecutionPromptedRestrictions.First(i => i.SQLColumn == ""Employees.FirstName"");
    if (restr.Value1.Length < 3) 
    {
        restr.ValidationErrors = ""Please enter 3 characters"";
        report.Cancel = true;
    }
"
                ),
            new Tuple<string, string>(
                "Copy restriction values",
@"ReportTask task = Model;
    Report report = task.Report;
    //get source and destination restrictions
    var source = report.Models.First(i => i.Name == ""name1"").Restrictions.First(i => i.SQLColumn == ""Orders.OrderDate"");
    var dest = report.Models.First(i => i.Name == ""name2"").Restrictions.First(i => i.SQLColumn == ""Employees.HireDate"");
    //copy all values
    dest.CopyForPrompt(source);
    dest.Prompt= PromptType.None;

    //or copy the properties
    dest.Operator = source.Operator;
    dest.Value1 = source.Value1;
    dest.Date1 = source.Date1;
    dest.Date1Keyword = source.Date1Keyword;
    dest.Value2 = source.Value2;
    dest.Date2 = source.Date2;
    dest.Date2Keyword = source.Date2Keyword;
    dest.EnumValues = source.EnumValues.ToList();
"
                ),
            new Tuple<string, string>(
                "Format final result cells before rendering",
@"ReportTask task = Model;
    Report report = task.Report;   
    //Note that this Task MUST BE executed at the step: 'Models generated, before rendering'
    foreach (var model in report.Models) 
    {
        foreach (var page in model.Pages) 
        {
            //Format page result table
            foreach (var line in page.PageTable.Lines) 
            {
                foreach (var cell in line) 
                {
                    if (cell.IsTitle) {
                        cell.FinalCssStyle = ""font-size:20px;color:blue;"";
                    }
                }
            }       
            //Format data result table
            foreach (var line in page.DataTable.Lines) 
            {
                foreach (var cell in line) 
                {
                    if (cell.Element != null && cell.Element.IsNumeric && cell.DoubleValue < 0) {
                        cell.FinalCssStyle = ""font-weight:bold;color:red;"";
                    }
                }
            }       
        }
    }
"
                ),
            new Tuple<string, string>(
                "Add borders to the final result tables",
@"ReportTask task = Model;
    Report report = task.Report;   
    //Note that this Task MUST BE executed at the step: 'Models generated, before rendering'
    foreach (var model in report.Models /*.Where(i => i.Name == "") */) 
    {
        foreach (var page in model.Pages) 
        {
            //Format data result table
            string style = ""solid"", width = ""1px"";
            int rowIndex = 0;
            foreach (var line in page.DataTable.Lines) 
            {
                int colIndex = 0;                
                foreach (var cell in line) 
                {
                    cell.FinalCssStyle = """";
                    if (rowIndex == 0) { //First line
                        cell.FinalCssStyle = string.Format(""border-top-style:{0};border-top-width:{1};"", style, width);
                    }
                    if (rowIndex == page.DataTable.RowCount -1) {  //Last line
                        cell.FinalCssStyle = string.Format(""border-bottom-style:{0};border-bottom-width:{1};"", style, width);
                    }
                    if (colIndex == 0) { //First column
                        cell.FinalCssStyle += string.Format(""border-left-style:{0};border-left-width:{1};"", style, width);
                    }
                    
                    //Columns
                    int modulo = model.GetElements(PivotPosition.Data).Count();
                    if (modulo == 0 || colIndex % modulo == 0 || colIndex == page.DataTable.ColumnCount -1) {
                        cell.FinalCssStyle += string.Format(""border-right-style:{0};border-right-width:{1};"", style, width);
                    }
                    colIndex++;
                }                
                rowIndex++;
            }       
        }
    }
"
                ),
            new Tuple<string, string>(
                "Keep only xx rows in the result tables",
@"ReportTask task = Model;
    Report report = task.Report;   
    //Note that this Task MUST BE executed at the step: 'Models generated, before rendering'
    foreach (var model in report.Models /*.Where(i => i.Name == "") */) 
    {
        foreach (var page in model.Pages) 
        {
            var dataTable = page.DataTable;
            var rowsToKeep = 10; //Number of body rows to keep
            if (dataTable != null && dataTable.Lines.Count > rowsToKeep) {
                var newLines = dataTable.Lines.Take(dataTable.BodyStartRow + rowsToKeep).ToList();
                //Add totals
                for (int i = dataTable.BodyEndRow; i < dataTable.RowCount; i++) {
                    newLines.Add(dataTable.Lines[i]);
                }
                dataTable.BodyEndRow = dataTable.BodyStartRow + rowsToKeep;
                dataTable.Lines = newLines;
            }
        }
    }
"
                ),
            new Tuple<string, string>(
                "Display the report input values",
@"ReportTask task = Model;
    Report report = task.Report;
    foreach (ReportRestriction restr in report.InputValues) {
        report.LogMessage(""[{0}]={1} Value={2}"", restr.DisplayNameEl, restr.DisplayText, restr.FirstValue); //You can use restr.Value1, restr.DisplayValue1, restr.FinalDate1, restr.EnumValues[0], restr.EnumDisplayValue, restr.FirstStringValue, restr.FirstNumericValue, restr.FirstDateValue
    }
    //Use also:
    //ReportRestriction restr = report.GetInputValueByName(""AnInputName"");
"
            ),
            new Tuple<string, string>(
                "Check that at least a restriction value is set",
@"ReportTask task = Model;
    Report report = task.Report;
	report.LogMessage(""Checking restrictions..."");
	bool noRestrictions = true;
	foreach (var restr in report.AllRestrictions.Where (i => i.Prompt != PromptType.None)) {
		if (restr.HasValue) {
			noRestrictions = false;
			break;
		}
	}

	if (noRestrictions)
	{
		foreach (var restr in report.AllRestrictions.Where (i => i.Prompt != PromptType.None).OrderBy(i => i.DisplayOrder)) {
			restr.ValidationErrors = report.TranslateRepository(""GeneralText"",""Report"",""Please enter at least a restriction..."");
			break;
		}
		report.Cancel = true;
	}
"
            ),
            new Tuple<string, string>(
                "Set a view parameter value",
@"ReportTask task = Model;
    Report report = task.Report;
    
    //Select a view by name
    var view = report.AllViews.FirstOrDefault(i => i.Name == ""View Name"");
    if (view != null) {
        //Set the parameter value: here for a ChartJS View, the chart title is got from the restriction value 
        view.SetParameter(""chartjs_title"", report.Models.First(i => i.Name.StartsWith(""Model Name Prefix"")).GetRestrictionByName(""Restriction Name"").EnumDisplayValue);
    }
"
            ),
            new Tuple<string, string>(
                "Disable or remove a view based on the security",
@"ReportTask task = Model;
    Report report = task.Report;
    
    if (report.SecurityContext != null && !report.SecurityContext.BelongsToGroup(""Security Group Name"")) {
        //The user does not belong to the security group, search the parent view
        var parentView = report.AllViews.FirstOrDefault(i => i.Name == ""Parent View Name"");
        if (parentView != null) {
            //Remove the view
            parentView.Views.RemoveAll(i => i.Name == ""View Name"");
        }
        //Or just disable the view
        foreach (var view in report.AllViews.Where(i => i.Name == ""View Name""))
        {
            view.Enabled = false; //The view will no be parsed and shown
        }
    }  
"
            ),
            new Tuple<string, string>(
                "Update the navigation link text",
@"ReportTask task = Model;
    Report report = task.Report;   
    //Note that this Task MUST BE executed at the step: 'Models generated, before rendering'
    
    foreach (var model in report.Models) 
    {
        foreach (var page in model.Pages) 
        {
            foreach (var line in page.DataTable.Lines) 
            {
                ResultCell cellFirstName = line.FirstOrDefault(i => i.Element != null && i.Element.Name == ""Employees.FirstName"");
                ResultCell cellLastName = line.FirstOrDefault(i => i.Element != null && i.Element.Name == ""Employees.LastName"");
                if (cellFirstName != null && cellLastName != null) {
                    //Change the sub-report link generic text
                    var link = cellLastName.Links.FirstOrDefault(i => i.Href.Contains(""Employee+Detail.srex""));
                    if (link != null) {
                        link.Text = ""View "" + cellFirstName.Value + "" "" + cellLastName.Value;
                    }
                }
            }       
        }
    }
"
            ),
            new Tuple<string, string>(
                "Change the connections for a specific report output execution",
@"ReportTask task = Model;
    Report report = task.Report;
    if (report.OutputToExecute != null && report.OutputToExecute.Name.StartsWith(""Your output name..."")) {
        //Execution for a given output, we can modify the connections of the models
        
        //Select a model to modify
        var model = report.Models.FirstOrDefault(i => i.Name.StartsWith(""Your model name...""));
        if (model != null) {
            //Select the new connection
            var connection = model.Source.Connections.FirstOrDefault(i => i.Name.StartsWith(""Your connection name...""));
            if (connection != null) {
                report.LogMessage(""Setting connection '{0}' to '{1}'"", connection.Name, model.Name);
                //Set it to the model
                model.ConnectionGUID = connection.GUID;
           },
        }
    }
"
                ),
            new Tuple<string, string>(
                "Load a report model Result Table and/or build its Result Pages",
@"ReportTask task = Model;
    Report report = task.Report;
    var model = report.GetReportModel(""aModelName"");
    
    //If loaded in a task, the model will not be loaded during the standard models generation process
    report.LogMessage(""Loading model Result Table for model '{0}'"", model.Name);
    task.Execution.LoadResultTableModel(model);
    while (!model.ExecResultTableLoaded) {
        System.Threading.Thread.Sleep(100);
    }

    report.LogMessage(""Building model Pages Result for model '{0}'"", model.Name);
    task.Execution.BuildResultPagesModel(model);       

    //If the task is executed after the standard models generation, these 2 flags may be reset before calling the methods
    //model.ExecResultTableLoaded = false; for LoadResultTableModel() to force the Load
    //model.ExecResultPagesBuilt = false; for BuildResultPagesModel to force the build
"
                ),
            new Tuple<string, string>(
                "Refresh Data Sources enumerated lists",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    helper.RefreshRepositoryEnums();

    //Force refresh of a given enum list got from a source
    //var el = task.Report.Sources.First(i => i.Name.StartsWith(""source name"")).MetaData.Enums.FirstOrDefault(i => i.Name == ""enum name"");
    //if (el != null) {
    //    el.RefreshEnum();
    //}
"
                ),
            new Tuple<string, string>(
                "Load a table from an Excel file",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    helper.LoadTableFromExcel(
        @""c:\temp\loadFolder"", //Folder used to store the files processed 
        @""c:\temp\excelFile.xlsx"", //source Excel file path
        ""ExcelTabName"", //source Excel Tab name
        ""DestinationTableName"", //destination table name
        false, //if true, the table is loaded for all connections defined in the Source
        1, //startRow = 1, 
        1, //startColumn = 1, 
        0, //endColumnIndex, if 0 all columns are taken
        0, //endRowIndex, if 0 all rows are taken
        false //optional, true to force the load, even if the file was not modified
    );

    //Several Tabs can be loaded using array of strings and LoadTablesFromExcel()
	helper.LoadTablesFromExcel(
        @""c:\temp\loadFolder"", //Folder used to store the files processed 
        @""c:\temp\excelFile.xlsx"", //source Excel file path
        new string[] {""ExcelTabName1"", ""ExcelTabName2"", ""ExcelTabName3""}, //array of source Excel Tab Name
        new string[] {""DestinationTableName1"", ""DestinationTableName2"", ""DestinationTableName3""}, //array of destination table name
        false // true to load in all connections
    );
    }
"
                ),
            new Tuple<string, string>(
                "Load a table from a CSV file",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    helper.LoadTableFromCSV(
        @""c:\temp\loadFolder"", //Folder used to store the files processed 
        @""c:\temp\aCSVFile.csv"", //source CSV file path
        ""DestinationTableName"", //destination table name
        null, //optional CSV separator (e.g. ',') 
        false, //optional, if true, the table is loaded for all connections defined in the Source
        true, //optional, if true, the MS Visual Basic Parser is used (to be used if values contain new line characters) otherwise the standard parser is used
        System.Text.Encoding.Default, //optional, CSV file encoding
        false //optional, true to force the load, even if the file was not modified
    );
"
                ),
            new Tuple<string, string>(
                "Load a table from a source table located in another source defined in the Repository",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    helper.LoadTableFromDataSource(
        ""DataSourceName"", //the name of the Report Data Source
        ""SourceSelectStatement"", //SQL Select Statement to get the source table
        ""DestinationTableName"", //destination table name
        false, //if true, the table is loaded for all connections defined in the Source
        """", //optional SQL Select Statement to get a Check table from the source connection
        """" //optional SQL Select Statement to get a Check table from the destination connection, 
        //if both source and destination Check tables are identicals, the table is not loaded
    );
"
                ),
            new Tuple<string, string>(
                "Query or update the database",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);

    //Get a value
    string name = (string) helper.ExecuteScalar(""select LastName from employees"");
    helper.LogMessage(""Name="" + name);

    //Execute a sql statement
    helper.ExecuteNonQuery(
        ""update employees set LastName = '' where 1=0"", //SQL statement to execute 
        false //if true, the statement is executed for all connections defined in the Source
    );

    //Load and parse a table
    var table = helper.LoadDataTable(""select LastName, FirstName from employees"");
    foreach (DataRow row in table.Rows) {
        helper.LogMessage($""{row[0].ToString()} {row[1].ToString()}"");
    }
"
                ),
            new Tuple<string, string>(
                "Execute a program and display Standard Output and Errors",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    helper.ExecuteProcess(@""executablePath"",""argument"",@""workingDirectory"");
    /*
    var proc = new System.Diagnostics.Process
    {
        StartInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = @""executablePath"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = @""workingDirectory"",
            Arguments = ""argument""
        }
    };
    proc.Start();
    string output = proc.StandardOutput.ReadToEnd();
    string err = proc.StandardError.ReadToEnd();
    if (!string.IsNullOrEmpty(err))
    {
        throw new Exception(err);
    }
    */
"
                ),
            new Tuple<string, string>(
                "Execute MS SQLServer Scripts (files *.sql) located in a directory",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    helper.ExecuteMSSQLScripts(
        @""scriptsDirectory"",
        false, //if true, the scripts are executed for all connections defined in the Source
        true, //if false, the execution continues even if an error occurs
        11 //error class level to consider an error versus information/warning
    );

    //Execute just one file
    helper.ExecuteMSSQLFile(
        @""C:\temp\aScript.sql"",
        false, //if true, the scripts are executed for all connections defined in the Source
        true, //if false, the execution continues even if an error occurs
        11 //error class level to consider an error versus information/warning
    );
"
                ),
            new Tuple<string, string>(
                "Database Helper configurations...",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    var dbHelper = helper.DatabaseHelper;
	// configuration of the database helper may be changed to control the table creation and load...	
	dbHelper.ColumnCharType = """"; //type of table created when text is detected
	dbHelper.ColumnIntegerType = """"; //type of table created when integer is detected
	dbHelper.ColumnNumericType = """"; //type of table created when numeric is detected
	dbHelper.ColumnDateTimeType = """"; //type of table created when datetime is detected
	dbHelper.ColumnCharLength = 0; //char length, 0 means auto size (or max for SQLServer)
	dbHelper.InsertBurstSize = 500; //number of insert per SQL command when inserting records in the destination table
    dbHelper.MaxDecimalNumber = -1; //if >= 0, the maximum number of decimals for numeric values in the INSERT command
	dbHelper.LoadBurstSize = 0; //number of records to load from the table (to be used with LoadSortColumn), 0 means to load all records in one query, otherwise several queries are performed
	dbHelper.LoadSortColumn = """"; //name of the column used to sort if LoadBurstSize is specified, 
    dbHelper.UseDbDataAdapter = false; //If true, the DbDataAdapter.Fill() is used instead of the DataReader
	dbHelper.DefaultEncoding = System.Text.Encoding.Default; //encoding used to read the CSV file 
	dbHelper.TrimText = true; //if true, all texts are trimmed when inserted in the destination table
	dbHelper.RemoveCrLf = false; //if true, the CrLf are removed from text when inserted in the destination table
	dbHelper.DebugMode = false; //if true, full debug traces are logged in dbHelper.DebugLog
	dbHelper.SelectTimeout = 0; //timeout for the select statement, 0 means no timeout
	dbHelper.InsertStartCommand = """"; //prefix text for the insert command
	dbHelper.InsertEndCommand = """"; //suffix for the insert command
"
                ),
            new Tuple<string, string>(
                "Database Helper methods overwrites...",
@"ReportTask task = Model;
    var helper = new TaskHelper(task);
    var dbHelper = helper.DatabaseHelper;
	// methods of the helper can be modified before the load...	

    dbHelper.MyGetTableCreateCommand = new CustomGetTableCreateCommand(delegate(DataTable table) {
        //return RootGetTableCreateCommand(table);
        //Root implementation may be the following...
        StringBuilder result = new StringBuilder();
        foreach (DataColumn col in table.Columns)
        {
            if (result.Length > 0) result.Append(',');
            result.AppendFormat(""{0} "", dbHelper.GetTableColumnName(col));
            result.Append(dbHelper.GetTableColumnType(col));
            result.Append("" NULL"");
        }
        return string.Format(""CREATE TABLE {0} ({1})"", dbHelper.GetDatabaseName(table.TableName), result);
    });

    dbHelper.MyGetTableColumnNames = new CustomGetTableColumnNames(delegate(DataTable table) {
        //return dbHelper.RootGetTableColumnNames(table);
        //Root implementation may be the following...
        var result = new System.Text.StringBuilder();
        foreach (DataColumn col in table.Columns)
        {
            if (result.Length > 0) result.Append(',');
            result.AppendFormat(""{0}"", dbHelper.GetTableColumnName(col));
        }
        return result.ToString();
    });

    dbHelper.MyGetTableColumnName = new CustomGetTableColumnName(delegate(DataColumn col) {
        //return dbHelper.RootGetTableColumnName(col);
        //Root implementation may be the following...
        return dbHelper.GetDatabaseName(col.ColumnName);
    });

    dbHelper.MyGetTableColumnType = new CustomGetTableColumnType(delegate(DataColumn col) {
        //if (col.ColumnName==""aColName"") return ""bigint""; 
        return dbHelper.RootGetTableColumnType(col);
    });

    dbHelper.MyGetTableColumnValues = new CustomGetTableColumnValues(delegate(DataRow row, string dateTimeFormat) {
        return dbHelper.RootGetTableColumnValues(row, dateTimeFormat);
    });

    dbHelper.MyGetTableColumnValue = new CustomGetTableColumnValue(delegate(DataRow row, DataColumn col, string dateTimeFormat) {
        //return dbHelper.RootGetTableColumnValue(row, col, datetimeFormat);
        //Root implementation may be the following...
        var result = new System.Text.StringBuilder();
        if (row.IsNull(col))
        {
            result.Append(""NULL"");
        }
        else if (dbHelper.IsNumeric(col))
        {
            result.AppendFormat(row[col].ToString().Replace(',', '.'));
        }
        else if (col.DataType.Name == ""DateTime"" || col.DataType.Name == ""Date"")
        {
            result.Append(Helper.QuoteSingle(((DateTime) row[col]).ToString(dateTimeFormat)));
        }
        else
        {
            string res = row[col].ToString();
            if (dbHelper.TrimText) res = res.Trim();
            if (dbHelper.RemoveCrLf) res = res.Replace(""\r"", "" "").Replace(""\n"", "" "");
            result.Append(Helper.QuoteSingle(res));
        }
        return result.ToString();
    });

    dbHelper.MyLoadDataTable = new CustomLoadDataTable(delegate(ConnectionType connectionType, string connectionString, string sql, DbConnection openConnection) {
        return new DataTable(); //Check current source implementation in TaskDatabaseHelper.cs
    });

    dbHelper.MyLoadDataTableFromExcel = new CustomLoadDataTableFromExcel(delegate(string excelPath, string tabName, int startRow, int startCol, int endCol, int endRow, bool hasHeader) {
        return ExcelHelper.LoadDataTableFromExcel(excelPath, tabName, startRow, startCol, endCol, endRow, hasHeader);
    });

    dbHelper.MyLoadDataTableFromCSV = new CustomLoadDataTableFromCSV(delegate(string csvPath, char? separator) {
        return ExcelHelper.LoadDataTableFromCSV(csvPath, separator, dbHelper.DefaultEncoding);
    });
"
                ),
        };


        const string sqlConnectionString = @"Server=aServer;Database=aDatabase;Trusted_Connection=True;TrustServerCertificate=True;";
        const string mySqlConnectionString = @"Server=aServer;Port=1234;Database=aDatabase;";
        const string postgreSQLConnectionString = @"Server=aServer;Port=5432;Database=aDatabase;";
        const string sqliteConnectionString = @"Data Source=c:\afolder\database.sqlite;";
        const string oracleConnectionString = "//Connection string using SID\r\nData Source=(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=oracleHost)(PORT=1521))(CONNECT_DATA=(SERVER=DEDICATED)(SID=aSID)));\r\n//Connection string using Service Name\r\nData Source=(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=oracleHost)(PORT=1521))(CONNECT_DATA=(SERVER=DEDICATED)(SERVICE_NAME=aServiceName)));";
        const string mongoConnectionString = @"mongodb+srv://%USER%:%PASSWORD%@aServer";
        const string odbcConnectionString = @"DSN=aDataSourceName;DATABASE=aDatabase";
        const string connectionScript = @"@{
    MetaConnection connection = Model;
    connection.DbConnection = Helper.DbConnectionFromConnectionString(connection.ConnectionType, connection.FullConnectionString); ;
    connection.DbConnection.Open();
}";
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext context)
        {
            if (context != null && context.Instance is ReportView && context.PropertyDescriptor.IsReadOnly) return UITypeEditorEditStyle.None;
            return UITypeEditorEditStyle.Modal;
        }

        public override object EditValue(ITypeDescriptorContext context, IServiceProvider provider, object value)
        {
            var svc = (IWindowsFormsEditorService)provider.GetService(typeof(IWindowsFormsEditorService));
            if (svc != null)
            {
                var frm = new TemplateTextEditorForm();

                string template = "", warning = "";
                string valueToEdit = (value == null ? "" : value.ToString());
                bool isReadOnly = context.PropertyDescriptor.IsReadOnly;
                //When set, the editor edits the content of an external script file instead of the property value (which stays the file name)
                bool editScriptFile = false;
                string scriptFileName = null;
                string scriptFolder = null;
                string scriptExtension = null;
                string scriptDefaultName = null;

                if (context.Instance is ReportView)
                {
                    var view = context.Instance as ReportView;
                    if (context.PropertyDescriptor.Name == "CustomTemplate")
                    {
                        if (string.IsNullOrEmpty(valueToEdit)) valueToEdit = view.ViewTemplateText;
                        template = view.Template.Text.Trim();
                        frm.Text = "Edit custom template";
                        frm.ObjectForCheckSyntax = view.Report;
                        isReadOnly = !view.UseCustomTemplate;
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "CustomConfiguration")
                    {
                        if (string.IsNullOrEmpty(valueToEdit)) valueToEdit = view.Template.Configuration;
                        template = view.Template.Configuration.Trim();
                        frm.Text = "Edit template configuration";
                        frm.ObjectForCheckSyntax = view.Template;
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is ReportViewPartialTemplate || context.Instance is PartialTemplatesEditor)
                {
                    var pt = context.Instance is ReportViewPartialTemplate ? context.Instance as ReportViewPartialTemplate : ((PartialTemplatesEditor)context.Instance).GetPartialTemplate(context.PropertyDescriptor.Name);
                    var templateText = pt.View.Template.GetPartialTemplateText(pt.Name);
                    if (string.IsNullOrEmpty(valueToEdit)) valueToEdit = templateText;
                    template = templateText;
                    frm.Text = "Edit custom partial template";
                    frm.ObjectForCheckSyntax = pt.View;
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                if (context.Instance is RootRenderer)
                {
                    var renderer = context.Instance as RootRenderer;
                    if (context.PropertyDescriptor.Name == "CustomTemplate")
                    {
                        if (string.IsNullOrEmpty(valueToEdit)) valueToEdit = renderer.ViewTemplateText;
                        template = renderer.Template.Text.Trim();
                        frm.Text = "Edit custom template";
                        frm.ObjectForCheckSyntax = renderer.Report;
                        isReadOnly = !renderer.UseCustomTemplate;
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is ReportTask)
                {
                    frm.ObjectForCheckSyntax = context.Instance;
                    if (context.PropertyDescriptor.Name == "BodyScript")
                    {
                        template = (context.Instance as ReportTask).DefaultBodyScript;
                        frm.Text = "Edit the body script";
                    }
                    else if (context.PropertyDescriptor.Name == "Script")
                    {
                        List<string> samples = new List<string>();
                        template = (context.Instance as ReportTask).DefaultScript;
                        frm.Text = "Edit task script";
                        foreach (var sample in tasksSamples)
                        {
                            samples.Add("@using System.Data\r\n@using System.Data.Common\r\n@{\r\n    //" + sample.Item1 + "\r\n    " + sample.Item2 + "}\r\n|" + sample.Item1);
                        }
                        frm.SetSamples(samples);
                    }
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                else if (context.Instance is FunctionsEditor)
                {
                    frm.ObjectForCheckSyntax = ((FunctionsEditor)context.Instance).SourceObject;
                    frm.Text = "Edit a function";
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                else if (context.Instance is ReportOutput)
                {
                    if (context.PropertyDescriptor.Name == "PreScript") template = razorPreOutputTemplate;
                    else if (context.PropertyDescriptor.Name == "PostScript") template = razorPostOutputTemplate;
                    frm.ObjectForCheckSyntax = context.Instance;
                    frm.Text = "Edit output script";
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                else if (context.Instance is Parameter || context.Instance is ParametersEditor)
                {
                    Parameter parameter = context.Instance is Parameter ? context.Instance as Parameter : ((ParametersEditor)context.Instance).GetParameter(context.PropertyDescriptor.Name);
                    if (parameter != null)
                    {
                        template = parameter.ConfigValue;
                        frm.Text = parameter.DisplayName;
                        ScintillaHelper.Init(frm.textBox, (string.IsNullOrEmpty(parameter.EditorLanguage) ? "" : parameter.EditorLanguage));
                        if (parameter.TextSamples != null) frm.SetSamples(parameter.TextSamples.ToList());
                    }
                }
                else if (context.Instance is Report)
                {
                    if (context.PropertyDescriptor.Name == "DisplayName")
                    {
                        template = displayNameTemplate;
                        frm.ObjectForCheckSyntax = (Report)context.Instance;
                        frm.Text = "Edit display name script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "InitScript")
                    {
                        template = razorInitScriptTemplate;
                        frm.ObjectForCheckSyntax = (Report)context.Instance;
                        frm.Text = "Edit the script executed when the report is initialized";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "NavigationScript")
                    {
                        template = razorModelReportNavigationScriptTemplate;
                        frm.ObjectForCheckSyntax = new NavigationLink() { Report = (Report)context.Instance };
                        frm.Text = "Edit the navigation script executed for the report";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "Guide")
                    {
                        template = razorGuideTemplate;
                        frm.ObjectForCheckSyntax = (Report)context.Instance;
                        frm.Text = "Edit the report guide (HTML, may contain Razor)";
                        ScintillaHelper.Init(frm.textBox, Lexer.Html);
                    }
                }
                else if (context.Instance is ReportElement)
                {
                    ReportElement element = context.Instance as ReportElement;
                    if (context.PropertyDescriptor.Name == "CellScript")
                    {
                        frm.Text = "Edit custom script for the cell";
                        template = razorCellScriptTemplate;
                        List<string> samples = new List<string>();
                        foreach (var sample in razorCellScriptSamples)
                        {
                            samples.Add("@{\r\n\t//" + sample.Item1 + "\r\n\tResultCell cell=Model;\r\n\tReportElement element = cell.Element;\r\n\tReportModel reportModel = element.Model;\r\n\tReport report = reportModel.Report;\r\n\t" + sample.Item2 + "}\r\n|" + sample.Item1);
                        }
                        frm.SetSamples(samples);

                        frm.ObjectForCheckSyntax = new ResultCell() { Element = element };
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "NavigationScript")
                    {
                        template = razorModelCellNavigationScriptTemplate;
                        frm.ObjectForCheckSyntax = new NavigationLink() { Cell = new ResultCell() { Element = element }, Report = element.Report };
                        frm.Text = "Edit the navigation script executed for the model";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "SQL")
                    {
                        frm.Text = element.Source.IsNoSQL ? "Edit custom Expression" : "Edit custom SQL";
                        ScintillaHelper.Init(frm.textBox, Lexer.Sql);
                        template = element.RawSQLColumn;
                        List<string> samples = new List<string>();
                        samples.Add(element.RawSQLColumn);
                        if (!string.IsNullOrEmpty(element.SQL) && !samples.Contains(element.SQL)) samples.Add(element.SQL);
                        frm.SetSamples(samples);
                        frm.textBox.WrapMode = WrapMode.Word;
                    }
                    else if (context.PropertyDescriptor.Name == "CellCss")
                    {
                        frm.Text = "Edit custom CSS";
                        ScintillaHelper.Init(frm.textBox, Lexer.Css);
                        List<string> samples = new List<string>();
                        samples.Add("text-align:right;");
                        samples.Add("text-align:center;");
                        samples.Add("text-align:left;");
                        samples.Add("font-style:italic;");
                        samples.Add("font-weight:bold;color:red;background-color:yellow;");
                        samples.Add("color:green;text-align:right;|color:black;|font-weight:bold;color:red;text-align:right;");
                        samples.Add("white-space: nowrap;");
                        frm.SetSamples(samples);
                        frm.textBox.WrapMode = WrapMode.Word;
                    }
                }
                else if (context.Instance is MetaColumn)
                {
                    if (context.PropertyDescriptor.Name == "Name")
                    {
                        frm.Text = "Edit column name";
                        ScintillaHelper.Init(frm.textBox, Lexer.Sql);
                        frm.textBox.WrapMode = WrapMode.Word;
                    }
                }
                else if (context.Instance is MetaEnum)
                {
                    if (context.PropertyDescriptor.Name == "Script")
                    {
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                        frm.ObjectForCheckSyntax = context.Instance;
                        template = scriptEnumTemplate;
                        frm.Text = "Edit the script to load the enumerated list values";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "ScriptDisplay")
                    {
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                        frm.ObjectForCheckSyntax = context.Instance;
                        template = scriptDisplayEnumTemplate;
                        frm.Text = "Edit the script to load dynamically the enumerated list values";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is MetaConnection)
                {
                    if (context.PropertyDescriptor.Name == "ConnectionString")
                    {
                        template = "";

                        List<string> samples = new List<string>();
                        try
                        {
                            OleDbEnumerator enumerator = new OleDbEnumerator();
                            DataTable table = enumerator.GetElements();
                            foreach (DataRow row in table.Rows)
                            {
                                var sourceName = row["SOURCES_NAME"].ToString();
                                if (!sourceName.ToLower().Contains("enumerator"))
                                {
                                    samples.Add(string.Format("Provider={0};Integrated Security=SSPI;Persist Security Info=False;Initial Catalog=Northwind;Data Source=localhost;|{1}", sourceName, row["SOURCES_DESCRIPTION"]));
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine(ex.Message);
                            samples.Add("Provider=SQLNCLI11;Integrated Security=SSPI;Persist Security Info=False;Initial Catalog=Northwind;Data Source=localhost;|SQLServer Native Client");
                        }
                        frm.SetSamples(samples);


                        frm.Text = "Edit the OLE DB Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "MSSqlServerConnectionString")
                    {
                        template = sqlConnectionString;
                        frm.Text = "Edit the MS SQLServer Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "MySQLConnectionString")
                    {
                        template = mySqlConnectionString;
                        frm.Text = "Edit the MySQL Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "OracleConnectionString")
                    {
                        template = oracleConnectionString;
                        frm.Text = "Edit the Oracle Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "PostgreSQLConnectionString")
                    {
                        template = postgreSQLConnectionString;
                        frm.Text = "Edit the PostgreSQL Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "SQLiteConnectionString")
                    {
                        template = sqliteConnectionString;
                        frm.Text = "Edit the SQLite Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "MongoDBConnectionString")
                    {
                        template = mongoConnectionString;
                        frm.Text = "Edit the Mongo DB Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "OdbcConnectionString")
                    {
                        template = odbcConnectionString;
                        frm.Text = "Edit the ODBC Connection string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "ConnectionScript")
                    {
                        template = connectionScript;
                        List<string> samples = new List<string>();
                        samples.Add(@"@using Microsoft.Data.SqlClient
@{
    //MS SQLServer Connection
    MetaConnection connection = Model;
    connection.DbConnection = new SqlConnection(connection.FullConnectionString);
    connection.DbConnection.Open();
}|MS SQLServer Connection");
                        samples.Add(@"@using Oracle.ManagedDataAccess.Client
@{
    //Oracle Connection
    MetaConnection connection = Model;
    if (OracleConfiguration.OracleDataSources.Count == 0) {
        OracleConfiguration.OracleDataSources.Add(""tnsName"", ""(DESCRIPTION = (ADDRESS = (PROTOCOL = TCP)(HOST = localhost)(PORT = 1521))(CONNECT_DATA = (SERVICE_NAME = ServiceName)(SERVER = dedicated)))"");
    }
    connection.DbConnection = new OracleConnection(connection.FullConnectionString);
    //connection.DbConnection = new OracleConnection($""Data Source=tnsName;User ID={connection.UserName};Password={connection.ClearPassword}"");
    connection.DbConnection.Open();
}|Oracle Connection");
                        frm.ObjectForCheckSyntax = context.Instance;
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                        frm.Text = "Edit the Connection script";

                        frm.SetSamples(samples);
                    }
                }
                else if (context.Instance is SealSecurity)
                {
                    if (context.PropertyDescriptor.Name == "Script" || context.PropertyDescriptor.Name == "ProviderScript")
                    {
                        template = ((SealSecurity)context.Instance).ProviderScript;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Security script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "TwoFAGenerationScript")
                    {
                        template = razorTwoFAGenerationScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Two-Factor Authentication Generation script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "TwoFACheckScript")
                    {
                        template = razorTwoFACheckScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Two-Factor Authentication Check script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "ResetPasswordScript")
                    {
                        template = razorResetPasswordScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Reset Password script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "ResetPasswordScript2")
                    {
                        template = razorResetPasswordScript2Template;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Reset Password script 2";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "ChangePasswordScript")
                    {
                        template = razorChangePasswordScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Change Password script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is MetaTable)
                {
                    if (context.PropertyDescriptor.Name == "DefinitionInitScript")
                    {
                        var table = context.Instance as MetaTable;
                        template = table.TableTemplate != null ? table.DefaultDefinitionInitScript : razorTableDefaultTemplate;

                        frm.ObjectForCheckSyntax = context.Instance;
                        frm.Text = "Edit the script executed before the table definition execution";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "DefinitionScript")
                    {
                        var table = context.Instance as MetaTable;
                        template = table.TableTemplate != null ? table.DefaultDefinitionScript : razorTableDefinitionScriptTemplate;

                        frm.ObjectForCheckSyntax = context.Instance;
                        frm.Text = "Edit the script to define the table";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "MongoStagesScript")
                    {
                        var table = context.Instance as MetaTable;
                        template = table.TableTemplate != null && table.MongoStagesScript != null ? table.MongoStagesScript : razorMongoStagesScriptTemplate;

                        frm.ObjectForCheckSyntax = context.Instance;
                        frm.Text = "Edit the script executed for a Mongo DB table before the table load";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                        if (table.GetBoolValue(MetaTable.ParameterNameMongoSync, true))
                        {
                            warning = "The script will be overwritten when the model is modified.\r\n\r\nSet the 'Generate Mongo DB Stages' parameter to False to keep the modified script.";
                        }
                    }
                    else if (context.PropertyDescriptor.Name == "LoadScript")
                    {
                        var table = context.Instance as MetaTable;
                        template = table.TableTemplate != null ? table.DefaultLoadScript : razorTableLoadScriptTemplate;

                        frm.ObjectForCheckSyntax = context.Instance;
                        frm.Text = "Edit the default script to load the table";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is ReportModel)
                {
                    if (context.PropertyDescriptor.Name == "PreLoadScript")
                    {
                        template = razorModelPreLoadScriptTemplateNoSQL;
                        frm.ObjectForCheckSyntax = context.Instance;
                        frm.Text = "Edit the script executed before table load";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "FinalScript")
                    {
                        template = razorModelFinalScriptTemplate;
                        frm.ObjectForCheckSyntax = context.Instance;
                        frm.Text = "Edit the final script executed for the model";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "LoadScript")
                    {
                        var model = (ReportModel)context.Instance;
                        if (!model.Source.IsNoSQL)
                        {
                            frm.Text = "Edit the script executed after table load";
                            template = razorModelLoadScriptTemplateNoSQL;
                        }
                        else
                        {
                            frm.Text = "Edit the script to load the table";
                            template = razorModelLoadScriptTemplate;
                            model.BuildQuery();
                            template = model.LINQLoadScript;
                        }
                        frm.ObjectForCheckSyntax = context.Instance;
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "LINQQueryScript")
                    {
                        template = ReportModel.DefaultLINQScriptTemplate;
                        frm.Text = "Edit the LINQ Query Script template used to generate the model (assign query2 from query)";
                        List<string> samples = new List<string>();
                        samples.Add("var query2 = query.Take(3); //Take the first 3 rows");
                        samples.Add("var query2 = query.Skip(2); //Skip the first 2 rows");
                        samples.Add("var query2 = query.TakeWhile(i => !string.IsNullOrEmpty(i.C0));");
                        samples.Add("var query2 = query.SkipWhile(i => i.C0 + i.C1 > 0);");
                        frm.SetSamples(samples);

                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is MetaSource && context.PropertyDescriptor.Name == "InitScript")
                {
                    template = razorSourceInitScriptTemplate;
                    frm.ObjectForCheckSyntax = context.Instance;
                    frm.Text = "Edit the init script of the source";
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                else if (context.Instance is OutputDevice && context.PropertyDescriptor.Name == "ProcessingScript")
                {
                    template = ((OutputDevice)context.Instance).GetProcessingScriptTemplate();
                    frm.ObjectForCheckSyntax = new Report();
                    frm.Text = "Edit the script executed when the output is processed";
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                else if (context.Instance is OutputEmailDevice)
                {
                    var device = ((OutputEmailDevice)context.Instance);
                    if (context.PropertyDescriptor.Name == "SmtpScript") template = OutputEmailDevice.SmtpScriptTemplate;
                    else if (context.PropertyDescriptor.Name == "SendGridScript") template = OutputEmailDevice.SendGridScriptTemplate;
                    else if (context.PropertyDescriptor.Name == "MSGraphScript") template = OutputEmailDevice.MSGraphScriptTemplate;
                    else if (context.PropertyDescriptor.Name == "MimeKitScript") template = OutputEmailDevice.MimeKitScriptTemplate;
                    frm.ObjectForCheckSyntax = new OutputEmailDevice.EmailDefinition();
                    frm.Text = "Edit the script executed to send the email";
                    ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                }
                else if (context.Instance is SealServerConfiguration)
                {
                    //use report tag to store current config
                    var report = new Report();
                    report.Tag = context.Instance;
                    if (context.PropertyDescriptor.Name == "WebMainAdditionalScript")
                    {
                        template = razorConfigurationWebMainAdditionalScriptTemplate;
                        frm.ObjectForCheckSyntax = new WebMainModel();
                        frm.Text = "Edit the Web Main Additional script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "WebSessionInitScript")
                    {
                        template = razorConfigurationWebSessionInitScriptTemplate;
                        frm.ObjectForCheckSyntax = new WebMainModel();
                        frm.Text = "Edit the Web Server Session init script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "InitScript")
                    {
                        template = razorConfigurationInitScriptTemplate;
                        frm.ObjectForCheckSyntax = report;
                        frm.Text = "Edit the root init script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "ReportCreationScript")
                    {
                        template = razorConfigurationReportCreationScriptTemplate;
                        frm.ObjectForCheckSyntax = report;
                        frm.Text = "Edit the script executed when a new report is created";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "RepositoryTranslationsScript")
                    {
                        template = razorConfigurationRepositoryTranslationsScriptTemplate;
                        frm.ObjectForCheckSyntax = Repository.Instance;
                        frm.Text = "Edit the script executed when the translations are initialized";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "AuditScript")
                    {
                        template = Audit.AuditScriptTemplate;
                        frm.ObjectForCheckSyntax = new Audit();
                        frm.Text = "Edit the script executed when a an audit event occurs";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "UploadCheckScript")
                    {
                        template = razorUploadCheckScriptTemplate;
                        frm.ObjectForCheckSyntax = new UploadCheck();
                        frm.Text = "Edit the script that checks the files uploaded in the folders";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "ScheduleCheckScript")
                    {
                        template = razorScheduleCheckScriptTemplate;
                        frm.ObjectForCheckSyntax = new ScheduleCheck();
                        frm.Text = "Edit the script that checks the schedules";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "FeedbackScript")
                    {
                        template = razorFeedbackScriptTemplate;
                        frm.ObjectForCheckSyntax = new ReportFeedback() { Security = Repository.Instance.Security };
                        frm.Text = "Edit the script that receives the feedbacks on the reports";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "RazorForbiddenTokens")
                    {
                        //Simple multi-line list (one forbidden substring per line) with proposed sample keywords.
                        //C# lexer so the // comments and the .NET type tokens are syntax-highlighted.
                        template = razorForbiddenTokensSample;
                        frm.Text = "Edit the Razor forbidden tokens (one substring per line)";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }
                else if (context.Instance is AIToolConfiguration)
                {
                    if (context.PropertyDescriptor.Name == "ProviderNames")
                    {
                        frm.Text = "Provider names (one per line)";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "Description")
                    {
                        frm.Text = "Description";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "ParametersSchema")
                    {
                        frm.Text = "JSON Schema string";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "ExecutionScriptFile")
                    {
                        //Edit the content of the external script file (the property keeps the file name)
                        editScriptFile = true;
                        scriptFileName = valueToEdit;
                        scriptFolder = Repository.Instance.AIScriptsFolder;
                        scriptExtension = ".cshtml";
                        scriptDefaultName = (context.Instance as AIToolConfiguration)?.Name;
                        template = razorAIToolExecutionScriptTemplate;
                        frm.ObjectForCheckSyntax = new AIToolConfiguration();
                        frm.Text = "Edit the AI Tool execution script file";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);

                        //Load the file content into the editor instead of the file name
                        valueToEdit = "";
                        if (!string.IsNullOrWhiteSpace(scriptFileName))
                        {
                            var scriptPath = Path.IsPathRooted(scriptFileName)
                                ? scriptFileName
                                : Path.Combine(scriptFolder, scriptFileName);
                            if (File.Exists(scriptPath)) valueToEdit = File.ReadAllText(scriptPath);
                        }
                    }
                }
                else if (context.Instance is AIAgentConfiguration)
                {
                    if (context.PropertyDescriptor.Name == "Description")
                    {
                        frm.Text = "Description";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "DefaultSystemPrompt")
                    {
                        frm.Text = "Default System Prompt";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "SystemPromptFile")
                    {
                        //Edit the content of the external system prompt file (the property keeps the file name)
                        editScriptFile = true;
                        scriptFileName = valueToEdit;
                        scriptFolder = Repository.Instance.AIPromptsFolder;
                        scriptExtension = ".md";
                        scriptDefaultName = (context.Instance as AIAgentConfiguration)?.Name;
                        frm.Text = "Edit the System Prompt file";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);

                        //Load the file content into the editor instead of the file name
                        valueToEdit = "";
                        if (!string.IsNullOrWhiteSpace(scriptFileName))
                        {
                            var scriptPath = Path.IsPathRooted(scriptFileName)
                                ? scriptFileName
                                : Path.Combine(scriptFolder, scriptFileName);
                            if (File.Exists(scriptPath)) valueToEdit = File.ReadAllText(scriptPath);
                        }
                    }
                    else if (context.PropertyDescriptor.Name == "SystemPromptScriptFile")
                    {
                        //Edit the content of the external system prompt script file (the property keeps the file name)
                        editScriptFile = true;
                        scriptFileName = valueToEdit;
                        scriptFolder = Repository.Instance.AIScriptsFolder;
                        scriptExtension = ".cshtml";
                        scriptDefaultName = (context.Instance as AIAgentConfiguration)?.Name + " context";
                        template = razorAIAgentPromptScriptTemplate;
                        frm.Text = "Edit the System Prompt script file (its output is appended to the system prompt)";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);

                        //Load the file content into the editor instead of the file name
                        valueToEdit = "";
                        if (!string.IsNullOrWhiteSpace(scriptFileName))
                        {
                            var scriptPath = Path.IsPathRooted(scriptFileName)
                                ? scriptFileName
                                : Path.Combine(scriptFolder, scriptFileName);
                            if (File.Exists(scriptPath)) valueToEdit = File.ReadAllText(scriptPath);
                        }
                    }
                    else if (context.PropertyDescriptor.Name == "SamplePromptsScriptFile")
                    {
                        //Edit the content of the external sample prompts script file (the property keeps the file name)
                        editScriptFile = true;
                        scriptFileName = valueToEdit;
                        scriptFolder = Repository.Instance.AIScriptsFolder;
                        scriptExtension = ".cshtml";
                        scriptDefaultName = (context.Instance as AIAgentConfiguration)?.Name + " samples";
                        template = razorAIAgentSamplePromptsScriptTemplate;
                        frm.Text = "Edit the Sample Prompts script file (one prompt per line in its output)";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);

                        //Load the file content into the editor instead of the file name
                        valueToEdit = "";
                        if (!string.IsNullOrWhiteSpace(scriptFileName))
                        {
                            var scriptPath = Path.IsPathRooted(scriptFileName)
                                ? scriptFileName
                                : Path.Combine(scriptFolder, scriptFileName);
                            if (File.Exists(scriptPath)) valueToEdit = File.ReadAllText(scriptPath);
                        }
                    }
                    else if (context.PropertyDescriptor.Name == "SamplePromptsFile")
                    {
                        //Edit the content of the external sample prompts file (the property keeps the file name)
                        editScriptFile = true;
                        scriptFileName = valueToEdit;
                        scriptFolder = Repository.Instance.AISamplePromptsFolder;
                        scriptExtension = ".md";
                        scriptDefaultName = (context.Instance as AIAgentConfiguration)?.Name;
                        frm.Text = "Edit the Sample Prompts file (one prompt per line, # for comments)";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);

                        //Load the file content into the editor instead of the file name
                        valueToEdit = "";
                        if (!string.IsNullOrWhiteSpace(scriptFileName))
                        {
                            var scriptPath = Path.IsPathRooted(scriptFileName)
                                ? scriptFileName
                                : Path.Combine(scriptFolder, scriptFileName);
                            if (File.Exists(scriptPath)) valueToEdit = File.ReadAllText(scriptPath);
                        }
                    }
                }
                else if (context.Instance is AISkillConfiguration)
                {
                    if (context.PropertyDescriptor.Name == "Description")
                    {
                        frm.Text = "Description";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);
                    }
                    else if (context.PropertyDescriptor.Name == "InstructionsFile")
                    {
                        //Edit the content of the external skill instructions file (the property keeps the file name)
                        editScriptFile = true;
                        scriptFileName = valueToEdit;
                        scriptFolder = Repository.Instance.AISkillsFolder;
                        scriptExtension = ".md";
                        scriptDefaultName = (context.Instance as AISkillConfiguration)?.Name;
                        frm.Text = "Edit the Skill Instructions file";
                        ScintillaHelper.Init(frm.textBox, Lexer.Null);

                        //Load the file content into the editor instead of the file name
                        valueToEdit = "";
                        if (!string.IsNullOrWhiteSpace(scriptFileName))
                        {
                            var scriptPath = Path.IsPathRooted(scriptFileName)
                                ? scriptFileName
                                : Path.Combine(scriptFolder, scriptFileName);
                            if (File.Exists(scriptPath)) valueToEdit = File.ReadAllText(scriptPath);
                        }
                    }
                }
                else if (context.Instance is SecurityGroup)
                {
                    if (context.PropertyDescriptor.Name == "FoldersScript")
                    {
                        template = foldersScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Folders Script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "FolderDetailScript")
                    {
                        template = folderDetailScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Folder Detail Script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                    else if (context.PropertyDescriptor.Name == "MenuScript")
                    {
                        template = menuScriptTemplate;
                        frm.ObjectForCheckSyntax = new SecurityUser(null);
                        frm.Text = "Edit the Menu Script";
                        ScintillaHelper.Init(frm.textBox, Lexer.Cpp);
                    }
                }

                if (!string.IsNullOrEmpty(template) && string.IsNullOrWhiteSpace(valueToEdit) && !isReadOnly)
                {
                    valueToEdit = template;
                }

                //Reset button
                if (!string.IsNullOrEmpty(template) && !isReadOnly) frm.SetResetText(template);

                frm.textBox.Text = valueToEdit.ToString();

                if (isReadOnly)
                {
                    frm.textBox.ReadOnly = true;
                    frm.okToolStripButton.Visible = false;
                    frm.cancelToolStripButton.Text = "Close";
                }
                frm.checkSyntaxToolStripButton.Visible = (frm.ObjectForCheckSyntax != null);
                frm.ContextInstance = context.Instance;
                frm.ContextPropertyDescriptor = context.PropertyDescriptor;

                if (svc.ShowDialog(frm) == DialogResult.OK)
                {
                    if (string.IsNullOrEmpty(template)) template = "";

                    if (editScriptFile)
                    {
                        //Persist the edited content to the external file; the property value stays the file name
                        if (!string.IsNullOrWhiteSpace(frm.textBox.Text))
                        {
                            var fileName = scriptFileName;
                            if (string.IsNullOrWhiteSpace(fileName))
                            {
                                //No file name yet: derive one from the object name (fallback to a GUID)
                                var baseName = scriptDefaultName;
                                if (string.IsNullOrWhiteSpace(baseName)) baseName = "ai_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                                foreach (var c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
                                fileName = baseName + scriptExtension;
                            }
                            var scriptPath = Path.IsPathRooted(fileName)
                                ? fileName
                                : Path.Combine(scriptFolder, fileName);
                            if (!Directory.Exists(scriptFolder)) Directory.CreateDirectory(scriptFolder);
                            File.WriteAllText(scriptPath, frm.textBox.Text);
                            value = Path.IsPathRooted(fileName) ? fileName : Path.GetFileName(fileName);
                        }
                        //Empty content: keep the existing file name unchanged
                    }
                    else if (frm.textBox.Text.Trim() != template.Trim() || string.IsNullOrEmpty(template)) value = frm.textBox.Text;
                    else if (frm.textBox.Text.Trim() == template.Trim() && !string.IsNullOrEmpty(template)) value = "";

                    if (context.Instance is FunctionsEditor)
                    {
                        if (frm.ObjectForCheckSyntax is ReportTask)
                        {
                            //Save in the Task Script
                            var task = (ReportTask)frm.ObjectForCheckSyntax;
                            task.Script = ((FunctionsEditor)context.Instance).ReplaceFunction(task.Script, context.PropertyDescriptor.DisplayName, value.ToString());
                        }
                        else if (frm.ObjectForCheckSyntax is MetaTable)
                        {
                            //Save in the MetaTable Load Script
                            var metaTable = (MetaTable)frm.ObjectForCheckSyntax;
                            metaTable.LoadScript = ((FunctionsEditor)context.Instance).ReplaceFunction(metaTable.LoadScript, context.PropertyDescriptor.DisplayName, value.ToString());
                        }
                    }

                    if (!string.IsNullOrEmpty(warning)) MessageBox.Show(warning, "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            return value;
        }
    }
}
