//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Data;
using System.Xml.Serialization;
using Seal.Helpers;
using System.ComponentModel;
using System.Data.OleDb;
using System.Threading;
using RazorEngine.Templating;
using System.Diagnostics;
using System.Data.Common;
using System.Data.Odbc;
using Microsoft.Data.SqlClient;
using System.Threading.Tasks;
using Oracle.ManagedDataAccess.Client;
using Npgsql;
using System.Data.SQLite;
using Newtonsoft.Json;


#if WINDOWS
using Seal.Forms;
using System.Drawing.Design;
using DynamicTypeDescriptor;
#endif

namespace Seal.Model
{
    /// <summary>
    /// A ReportModel defines how to generate the Result Set (Data Table) and Series from the database.
    /// </summary>
    public class ReportModel : ReportComponent
    {
        const string DefaultClause = "<Default Clause>";
        /// <summary>
        /// Default template proposed for the LINQ query script
        /// </summary>
        public const string DefaultLINQScriptTemplate = "var query2 = query.Distinct();";

#if WINDOWS
        #region Editor
        protected override void UpdateEditorAttributes()
        {
            if (_dctd != null)
            {
                //Disable all properties
                foreach (var property in Properties) property.SetIsBrowsable(false);

                //Then enable
                GetProperty("SourceGUID").SetIsBrowsable(true);
                GetProperty("SourceGUID").SetIsReadOnly(MasterModel != null);

                GetProperty("ConnectionGUID").SetIsBrowsable(true);

                GetProperty("CommonRestrictions").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("PreLoadScript").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("ReferenceModelGUID").SetIsBrowsable(true);
                GetProperty("ExecutionSet").SetIsBrowsable(true);
                GetProperty("ShareResultTable").SetIsBrowsable(true);
                GetProperty("PrintQuery").SetIsBrowsable(true);
                GetProperty("TotalLabel").SetIsBrowsable(true);
                GetProperty("SubTotalLabel").SetIsBrowsable(true);

                GetProperty("LoadScript").SetIsBrowsable(!IsSubModel);
                GetProperty("FinalScript").SetIsBrowsable(!IsSubModel);
                if (Source.IsNoSQL)
                {
                    GetProperty("LoadScript").SetDisplayName("LINQ load script");
                    GetProperty("LoadScript").SetDescription("The Razor Script used to load the data in the table. If empty, the load script defined in the master table is used.");
                }
                else
                {
                    GetProperty("LoadScript").SetDisplayName("Post load script");
                    GetProperty("LoadScript").SetDescription("Optional Razor Script to modify the result table of the model just after the database load.");
                }
                GetProperty("ShowFirstLine").SetIsBrowsable(!IsSubModel);
                GetProperty("MaxNumberOfRecords").SetIsBrowsable(!IsSubModel);

                GetProperty("UseSelectDistinct").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("SqlSelect").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("SqlFrom").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("SqlGroupBy").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("SqlOrderBy").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("SqlCTE").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("LINQQueryScript").SetIsBrowsable(Source.IsNoSQL);
                GetProperty("SubModelsSetRestr").SetIsBrowsable(Source.IsNoSQL);
                GetProperty("SubModelsSetAggr").SetIsBrowsable(Source.IsNoSQL);

                GetProperty("PreSQL").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("PostSQL").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("IgnorePrePostError").SetIsBrowsable(!Source.IsNoSQL);
                GetProperty("CommandTimeout").SetIsBrowsable(!Source.IsNoSQL);

                GetProperty("Alias").SetIsBrowsable(IsSQLModel);
                GetProperty("KeepColNames").SetIsBrowsable(IsSQLModel);
                GetProperty("UseRawSQL").SetIsBrowsable(IsSQLModel);

                GetProperty("JoinOverrides").SetIsBrowsable(!IsSQLModel);

                GetProperty("HelperViewJoins").SetIsBrowsable(!IsSQLModel);
                GetProperty("HelperViewJoins").SetIsReadOnly(true);

                TypeDescriptor.Refresh(this);
            }
        }
        #endregion

#endif
        /// <summary>
        /// Creates a default report model
        /// </summary>
        /// <returns></returns>
        public static ReportModel Create()
        {
            return new ReportModel() { GUID = Guid.NewGuid().ToString() };
        }

        /// <summary>
        /// The source used to build the model
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Model definition"), DisplayName("Source"), Description("The source used to build the model."), Id(1, 1)]
        [TypeConverter(typeof(MetaSourceConverter))]
#endif
        public string SourceGUID { get; set; }

        /// <summary>
        /// GUID of the connection used to build the model
        /// </summary>
        protected string _connectionGUID = ReportSource.DefaultReportConnectionGUID;
        /// <summary>
        /// The connection used to build the model
        /// </summary>
#if WINDOWS
        [DefaultValue(ReportSource.DefaultReportConnectionGUID)]
        [DisplayName("Connection"), Description("The connection used to build the model."), Category("Model definition"), Id(2, 1)]
        [TypeConverter(typeof(SourceConnectionConverter))]
#endif
        public string ConnectionGUID
        {
            get
            {
                if (_connectionGUID != ReportSource.DefaultReportConnectionGUID && _connectionGUID != ReportSource.DefaultRepositoryConnectionGUID)
                {
                    if (Source != null && !Source.Connections.Exists(i => i.GUID == _connectionGUID) && !Source.TempConnections.Exists(i => i.GUID == _connectionGUID)) _connectionGUID = ReportSource.DefaultReportConnectionGUID;
                }
                return _connectionGUID;
            }
            set { _connectionGUID = value; }
        }

        /// <summary>
        /// The current MetaConnection of the model
        /// </summary>
        [XmlIgnore]
        public MetaConnection Connection
        {
            get
            {
                MetaConnection result = Source.Connection;
                if (_connectionGUID == ReportSource.DefaultReportConnectionGUID) result = Source.Connection;
                else if (_connectionGUID == ReportSource.DefaultRepositoryConnectionGUID) result = Source.RepositoryConnection;
                else result = Source.Connections.FirstOrDefault(i => i.GUID == _connectionGUID);
                if (result == null && Source.Connections.Count > 0)
                {
                    result = Source.Connections[0];
                }
                return result;
            }
        }

        /// <summary>
        /// List of common restrictions and values involved in the model. Common Restrictions or Values are defined in the SQL (Pre, Post, Table SQL, Where Clause, etc.) with the '{CommonRestriction_' or '{CommonValue_' keywords (e.g. {CommonRestriction_Amount} to create a common restriction named 'Amount')
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Common restrictions and values"), Description("List of common restrictions and values involved in the model. Common Restrictions or Values are defined in the SQL (Pre, Post, Table SQL, Where Clause, etc.) with the '{CommonRestriction_' or '{CommonValue_' keywords (e.g. {CommonRestriction_Amount} to create a common restriction named 'Amount')"), Id(3, 1)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<ReportRestriction> CommonRestrictions { get; set; } = new List<ReportRestriction>();
        /// <summary>
        /// Xml serialization helper: serialize CommonRestrictions only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeCommonRestrictions() { return CommonRestrictions.Count > 0; }

        /// <summary>
        /// If set, restrictions and elements from the referenced model are inserted to the current model. This enables the sharing of restrictions and elements among different models. The position of the element inserted can be specified in the element property 'Insert position' in the referenced model. 
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Model definition"), DisplayName("Reference model"), Description("If set, restrictions and elements from the referenced model are inserted to the current model. This enables the sharing of restrictions and elements among different models. The position of the element inserted can be specified in the element property 'Insert position' in the referenced model."), Id(4, 1)]
        [TypeConverter(typeof(ReportModelConverter))]
#endif
        public string ReferenceModelGUID { get; set; }
        /// <summary>
        /// Xml serialization helper: serialize ReferenceModelGUID only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeReferenceModelGUID() { return !string.IsNullOrEmpty(ReferenceModelGUID); }

        /// <summary>
        /// Current reference model if any
        /// </summary>
        [XmlIgnore]
        public ReportModel ReferenceModel
        {
            get
            {
                if (string.IsNullOrEmpty(ReferenceModelGUID)) return null;
                return _report.Models.FirstOrDefault(i => i.GUID == ReferenceModelGUID);
            }
        }


        /// <summary>
        /// Optional Razor Script to modify the result table of the model just before the database load
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Pre load script"), Description("Optional Razor Script to modify the result table of the model just before the database load."), Id(5, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string PreLoadScript { get; set; }

        /// <summary>
        /// If not empty, overwrites default query script template used to generate the LINQ query
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("LINQ query script template"), Description("If not empty, overwrites default query script template used to generate the LINQ query."), Id(6, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string LINQQueryScript { get; set; }

        /// <summary>
        /// The Razor Script used to load the data in the table. If empty, the load script defined in the master table is used.
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Load script"), Description("The Razor Script used to load the data in the table. If empty, the LINQ Query generated is used."), Id(7, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string LoadScript { get; set; }

        private bool _subModelsSetRestr = true;
        /// <summary>
        /// If true, restrictions and theirs values defined for the LINQ model are automatically copied to the sub-models.
        /// </summary>
#if WINDOWS
        [Category("Sub-Models generation"), DisplayName("Synchronize restrictions"), Description("If true, restrictions and theirs values defined for the LINQ model are automatically copied to the sub-models."), Id(1, 3)]
        [DefaultValue(true)]
#endif
        public bool SubModelsSetRestr
        {
            get
            {
                return _subModelsSetRestr;
            }
            set
            {
                bool updateModels = (Report != null && _subModelsSetRestr != value);
                _subModelsSetRestr = value;
                if (updateModels) BuildQuery(false, true);
            }
        }
        /// <summary>
        /// Xml serialization helper: serialize SubModelsSetRestr only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSubModelsSetRestr() { return !_subModelsSetRestr; }


        private bool _subModelsSetAggr = true;
        /// <summary>
        /// If true, aggregates are copied to sub-models elements, otherwise the sub-models elements have no aggregate. This may impact the final performances and results (especially for Count or Average aggregates). 
        /// </summary>
#if WINDOWS
        [Category("Sub-Models generation"), DisplayName("Synchronize aggregates"), Description("If true, aggregates are copied to sub-models elements, otherwise the sub-models elements have no aggregate. This may impact the final performances and results (especially for Count or Average aggregates)."), Id(5, 3)]
        [DefaultValue(true)]
#endif
        public bool SubModelsSetAggr
        {
            get
            {
                return _subModelsSetAggr;
            }
            set
            {
                bool updateModels = (Report != null && _subModelsSetAggr != value);
                _subModelsSetAggr = value;
                if (updateModels) BuildQuery(false, true);
            }
        }
        /// <summary>
        /// Xml serialization helper: serialize SubModelsSetAggr only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSubModelsSetAggr() { return !_subModelsSetAggr; }

        /// <summary>
        /// Optional Razor Script to modify the model after its generation
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Final script"), Description("Optional Razor Script to modify the model after its generation."), Id(7, 1)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string FinalScript { get; set; }

        /// <summary>
        /// During the models generation, the models of the same Set Number are generated in parallel at the same time. The models with Set 1 are executed first at the same time, then models with Set 2, etc. This can be used if models depends on other models.
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Execution set"), Description("During the models generation, the models of the same Set Number are generated in parallel at the same time. The models with Set 1 are executed first at the same time, then models with Set 2, etc. This can be used if models depends on other models."), Id(10, 1)]
        [DefaultValue(1)]
#endif
        public int ExecutionSet { get; set; } = 1;

        /// <summary>
        /// If true and several models have the same SQL or Script definiton, one result table is generated and shared for those models (Optimization).
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Share result table"), Description("If true and several models have the same SQL or Script definiton, one result table is generated and shared for those models (Optimization)."), Id(11, 1)]
        [DefaultValue(true)]
#endif
        public bool ShareResultTable { get; set; } = true;
        /// <summary>
        /// Xml serialization helper: serialize ShareResultTable only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeShareResultTable() { return !ShareResultTable; }

        /// <summary>
        /// If true, the query is printed in the report messages (for debug purpose).
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Print query"), Description("If true, the LINQ or SQL Query is printed in the report messages (for debug purpose)."), Id(12, 1)]
        [DefaultValue(false)]
#endif
        public bool PrintQuery { get; set; } = false;
        /// <summary>
        /// Xml serialization helper: serialize PrintQuery only if true
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializePrintQuery() { return PrintQuery; }

        /// <summary>
        /// If true and the table has column values, the first line used for titles is generated in the table header
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Show first header line"), Description("If true and the table has column values, the first line used for titles is generated in the table header."), Id(13, 1)]
        [DefaultValue(true)]
#endif
        public bool ShowFirstLine { get; set; } = true;
        /// <summary>
        /// Xml serialization helper: serialize ShowFirstLine only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeShowFirstLine() { return !ShowFirstLine; }

        /// <summary>
        /// Label for the total cell of the table footer line
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Total label"), Description("Label for the total cell of the table footer line."), Id(14, 1)]
        [DefaultValue("Total")]
#endif
        public string TotalLabel { get; set; } = "Total";

        /// <summary>
        /// Label for the sub total cell title
        /// </summary>
#if WINDOWS
        [Category("Model definition"), DisplayName("Subtotal label"), Description("Label for the sub total cell title."), Id(15, 1)]
        [DefaultValue("Subtotal")]
#endif
        public string SubTotalLabel { get; set; } = "Subtotal";

        /// <summary>
        /// Alias name used for the table defining the select
        /// </summary>
#if WINDOWS
        [Category("SQL Model Options"), DisplayName("Alias name"), Description("Alias name used for the table defining the select."), Id(1, 2)]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string Alias
        {
            get { return Table != null ? Table.Alias : Name; }
            set { if (Table != null) Table.Alias = value; }
        }
        /// <summary>
        /// Xml serialization helper: serialize Alias only for a SQL Model
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeAlias() { return IsSQLModel; }

        /// <summary>
        /// If true, the column names of the source a kept when building the metadata columns
        /// </summary>
#if WINDOWS
        [Category("SQL Model Options"), DisplayName("Keep column names"), Description("If true, the column names of the source a kept when building the metadata columns."), Id(2, 2)]
        [DefaultValue(false)]
#endif
        public bool KeepColNames
        {
            get { return Table != null ? Table.KeepColumnNames : false; }
            set { if (Table != null) Table.KeepColumnNames = value; }
        }
        /// <summary>
        /// Xml serialization helper: serialize KeepColNames only for a SQL Model
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeKeepColNames() { return IsSQLModel; }

        /// <summary>
        /// If true, the raw source SQL is used to generate the result table instead of using a 'select * from (Source SQL) a' statement. In this case, aggregations, restrictions and custom SQL are not applied
        /// </summary>
#if WINDOWS
        [Category("SQL Model Options"), DisplayName("Use raw SQL"), Description("If true, the raw source SQL is used to generate the result table instead of using a 'select * from (Source SQL) a' statement. In this case, aggregations, restrictions and custom SQL are not applied."), Id(3, 2)]
        [DefaultValue(false)]
#endif
        public bool UseRawSQL { get; set; } = false;
        /// <summary>
        /// Xml serialization helper: serialize UseRawSQL only for a SQL Model
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeUseRawSQL() { return IsSQLModel; }


        /// <summary>
        /// If true, SELECT DISTINCT clause clause is used by default for the model if no aggregate is defined
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Use SELECT Distinct"), Description("If true, SELECT DISTINCT clause is used by default for the model if no aggregate is defined."), Id(2, 3)]
        [DefaultValue(true)]
#endif
        public bool UseSelectDistinct { get; set; } = true;
        /// <summary>
        /// Xml serialization helper: serialize UseSelectDistinct only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeUseSelectDistinct() { return !UseSelectDistinct; }

        /// <summary>
        /// Limit the number of records loaded for the model. A value of 0 means no limitation. The implementation at server side is only done for MS SQLServer, Oracle and MYSQL
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Maximum number of records"), Description("Limit the number of records loaded for the model. A value of 0 means no limitation. The implementation at server side is only done for MS SQLServer, Oracle and MYSQL."), Id(3, 3)]
        [DefaultValue(0)]
#endif
        public int MaxNumberOfRecords { get; set; } = 0;
        /// <summary>
        /// Xml serialization helper: serialize MaxNumberOfRecords only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeMaxNumberOfRecords() { return MaxNumberOfRecords != 0; }

        string _sqlSelect;
        /// <summary>
        /// If not empty, overwrite the SELECT clause in the generated SQL statement (e.g 'SELECT TOP 10', 'SELECT')
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Select Clause"), Description("If not empty, overwrites the SELECT clause in the generated SQL statement (e.g 'SELECT TOP 10', 'SELECT')."), Id(4, 3)]
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string SqlSelect
        {
            get { return (_sqlSelect == DefaultClause) ? "" : _sqlSelect; }
            set { _sqlSelect = value; }
        }

        string _sqlFrom;
        /// <summary>
        /// If not empty, overwrite the FROM clause in the generated SQL statement
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("From Clause"), Description("If not empty, overwrites the FROM clause in the generated SQL statement."), Id(5, 3)]
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string SqlFrom
        {
            get { return (_sqlFrom == DefaultClause) ? "" : _sqlFrom; }
            set { _sqlFrom = value; }
        }

        string _sqlGroupBy;
        /// <summary>
        /// If not empty, overwrite the GROUP BY clause in the generated SQL statement
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Group By Clause"), Description("If not empty, overwrites the GROUP BY clause in the generated SQL statement."), Id(6, 3)]
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string SqlGroupBy
        {
            get { return (_sqlGroupBy == DefaultClause) ? "" : _sqlGroupBy; }
            set { _sqlGroupBy = value; }
        }

        string _sqlOrderBy;
        /// <summary>
        /// If not empty, overwrite the ORDER BY clause in the generated SQL statement
        /// </summary>
#if WINDOWS
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [Category("SQL"), DisplayName("Order By Clause"), Description("If not empty, overwrites the ORDER BY clause in the generated SQL statement."), Id(7, 3)]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string SqlOrderBy
        {
            get { return (_sqlOrderBy == DefaultClause) ? "" : _sqlOrderBy; }
            set { _sqlOrderBy = value; }
        }

        string _sqlCTE;
        /// <summary>
        /// If not empty, overwrite the CTE (Common Table Expressions) clause in the generated SQL statement
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Common Table Expressions Clause"), Description("If not empty, overwrites the CTE (Common Table Expressions) clause in the generated SQL statement."), Id(8, 3)]
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string SqlCTE
        {
            get { return (_sqlSelect == DefaultClause) ? "" : _sqlCTE; }
            set { _sqlCTE = value; }
        }


        /// <summary>
        /// SQL Statement executed before the main query. The statement may contain Razor script if it starts with '@'.
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Pre SQL Statement"), Description("SQL Statement executed before the main query. The statement may contain Razor script if it starts with '@'."), Id(9, 3)]
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string PreSQL { get; set; }

        /// <summary>
        /// SQL Statement executed after the main query. The statement may contain Razor script if it starts with '@'.
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Post SQL Statement"), Description("SQL Statement executed after the main query. The statement may contain Razor script if it starts with '@'."), Id(10, 3)]
        [Editor(typeof(SQLEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string PostSQL { get; set; }

        /// <summary>
        /// If true, errors occuring during the Pre or Post SQL statements are ignored and the execution continues
        /// </summary>
#if WINDOWS
        [Category("SQL"), DisplayName("Ignore Pre and Post SQL Errors"), Description("If true, errors occuring during the Pre or Post SQL statements are ignored and the execution continues."), Id(11, 3)]
        [DefaultValue(false)]
#endif
        public bool IgnorePrePostError { get; set; } = false;

        /// <summary>
        /// "Default Timeout in seconds for the SQL Statements executed to load the model. -1 means the use of the Timeout defined in the connection. 0 means no Timeout.
        /// </summary>
#if WINDOWS
        [DefaultValue(-1)]
        [Category("SQL"), DisplayName("Command Timeout"), Description("Default Timeout in seconds for the SQL Statements executed to load the model. -1 means the use of the Timeout defined in the connection. 0 means no Timeout."), Id(12, 3)]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public int CommandTimeout { get; set; } = -1;
        /// <summary>
        /// Xml serialization helper: serialize CommandTimeout only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeCommandTimeout() { return CommandTimeout != -1; }

        /// <summary>
        /// List of Joins used to perform the query and joins the tables involved. By default, all Joins available in the Data Source are used.
        /// </summary>
        public List<string> JoinsToUse { get; set; } = new List<string>();
        /// <summary>
        /// Xml serialization helper: serialize JoinsToUse only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeJoinsToUse() { return JoinsToUse.Count > 0; }

        /// <summary>
        /// List of the joins of the Data Source changed for the model: join not used, or join type, bi-directional flag, weight changed, or SQL added to the join clause.
        /// </summary>
#if WINDOWS
        [Category("Join preferences"), DisplayName("Joins of the model"), Description("Joins of the Data Source used to link the tables of the model. A join can be excluded, or changed for the model only: join type (inner, left outer, right outer), bi-directional flag, weight, SQL added to the join clause. By default, all joins are used as they are defined in the Data Source."), Id(2, 4)]
        [Editor(typeof(EntityCollectionEditor), typeof(UITypeEditor))]
#endif
        public List<JoinOverride> JoinOverrides { get; set; } = new List<JoinOverride>();
        /// <summary>
        /// Xml serialization helper: serialize JoinOverrides only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeJoinOverrides() { return JoinOverrides.Count(i => !i.IsEmpty) > 0; }

        /// <summary>
        /// Editor helper: init the list with one item per join of the Data Source. Returns true if the former list of joins to use has been converted into joins not used.
        /// </summary>
        public bool InitJoinOverrides()
        {
            bool result = JoinsToUse.Count > 0;
            foreach (var join in Source.MetaData.Joins.Where(i => i.LeftTable != null && i.RightTable != null))
            {
                var joinOverride = JoinOverrides.FirstOrDefault(i => i.JoinGUID == join.GUID);
                if (joinOverride == null)
                {
                    joinOverride = new JoinOverride() { JoinGUID = join.GUID };
                    JoinOverrides.Add(joinOverride);
                }
                joinOverride.Join = join;
                //The former list of joins to use is replaced by the joins not used: a join added later to the Data Source can then be used by the model
                if (JoinsToUse.Count > 0 && !JoinsToUse.Contains(join.GUID)) joinOverride.Exclude = true;
            }
            JoinsToUse.Clear();
            JoinOverrides.Sort((a, b) => string.Compare(a.Join != null ? a.Join.Name : a.JoinGUID, b.Join != null ? b.Join.Name : b.JoinGUID, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        /// <summary>
        /// Editor helper: remove the items that do not change their join
        /// </summary>
        public void CleanJoinOverrides()
        {
            JoinOverrides.RemoveAll(i => i.IsEmpty);
        }

        /// <summary>
        /// Joins of the Data Source that can be used to link the tables of the model, with the changes defined for the model
        /// </summary>
        public List<MetaJoin> GetModelJoins()
        {
            var result = new List<MetaJoin>();
            foreach (var join in Source.MetaData.Joins.Where(i => i.LeftTableGUID != null))
            {
                if (JoinsToUse.Count > 0 && !JoinsToUse.Contains(join.GUID)) continue;

                var joinOverride = JoinOverrides.FirstOrDefault(i => i.JoinGUID == join.GUID);
                if (joinOverride == null) result.Add(join);
                else if (!joinOverride.Exclude) result.Add(joinOverride.GetJoin(join, IsLINQ));
            }
            return result;
        }

        /// <summary>
        /// Helper to view the joins chosen for the model
        /// </summary>
#if WINDOWS
        [Category("Join preferences"), DisplayName("View joins evaluated"), Description("Show the joins chosen to link the tables of the model: the ones having the minimal total weight. This may be used to understand if a join definition is missing in the source, or if a join weight has to be changed."), Id(10, 4)]
        [Editor(typeof(HelperEditor), typeof(UITypeEditor))]
#endif
        public string HelperViewJoins
        {
            get { return "<Click to view the joins evaluated for the model>"; }
        }

        /// <summary>
        /// List of SQL Sub-models involved in a LINQ Model 
        /// </summary>
        public List<ReportModel> LINQSubModels { get; set; } = new List<ReportModel>();
        /// <summary>
        /// Xml serialization helper: serialize LINQSubModels only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeLINQSubModels() { return LINQSubModels != null && LINQSubModels.Count > 0; }

        /// <summary>
        /// List of SQL Sub-tables involved in a LINQ Model 
        /// </summary>
        public List<MetaTable> LINQSubTables { get; set; } = new List<MetaTable>();
        /// <summary>
        /// Xml serialization helper: serialize LINQSubTables only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeLINQSubTables() { return LINQSubTables != null && LINQSubTables.Count > 0; }

        /// <summary>
        /// Current report source
        /// </summary>
        [XmlIgnore]
        public ReportSource Source
        {
            get
            {
                if (_report.Sources.Count == 0) throw new Exception("This report has no source defined");

                ReportSource result = _report.Sources.FirstOrDefault(i => i.GUID == SourceGUID);
                if (result == null)
                {
                    result = _report.Sources.FirstOrDefault(i => i.MetaSourceGUID == SourceGUID);
                    if (result == null)
                    {
                        result = _report.Sources[0];
                        SourceGUID = result.GUID;
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// Master model if the model is a sub-model for LINQ source
        /// </summary>
        [XmlIgnore]
        public ReportModel MasterModel;

        /// <summary>
        /// True if the model has series defined
        /// </summary>
        [XmlIgnore]
        public bool HasSerie
        {
            get
            {
                return Elements.Exists(i => i.IsSerie && i.PivotPosition == PivotPosition.Data);
            }
        }

        /// <summary>
        /// True if the model has subtotals
        /// </summary>
        [XmlIgnore]
        public bool HasSubTotals
        {
            get
            {
                return Elements.Exists(i => i.PivotPosition == PivotPosition.Row && i.ShowSubTotals) && Elements.Exists(i => i.PivotPosition == PivotPosition.Data);
            }
        }

        /// <summary>
        /// True if the model has elements with EmptyRepeated
        /// </summary>
        [XmlIgnore]
        public bool HasEmptyRepeated
        {
            get
            {
                return Elements.Exists(i => i.PivotPosition == PivotPosition.Row && i.EmptyRepeated);
            }
        }

        /// <summary>
        /// True if the model has a primary axis for a serie
        /// </summary>
        [XmlIgnore]
        public bool HasPrimaryYAxis
        {
            get
            {
                return Elements.Exists(i => i.YAxisType == AxisType.Primary && i.PivotPosition == PivotPosition.Data && i.IsSerie);
            }
        }

        /// <summary>
        /// True if the model has a secondary axis for a serie
        /// </summary>
        [XmlIgnore]
        public bool HasSecondaryYAxis
        {
            get
            {
                return Elements.Exists(i => i.YAxisType == AxisType.Secondary && i.PivotPosition == PivotPosition.Data && i.IsSerie);
            }
        }

        /// <summary>
        /// True if the model has an ECharts serie
        /// </summary>
        [XmlIgnore]
        public bool HasEChartsSerie
        {
            get
            {
                return Elements.Exists(i => i.EChartsSerie != EChartsSerieDefinition.None && i.PivotPosition == PivotPosition.Data);
            }
        }

        /// <summary>
        /// True if the model has a Chart JS serie
        /// </summary>
        [XmlIgnore]
        public bool HasChartJSSerie
        {
            get
            {
                return Elements.Exists(i => i.ChartJSSerie != ChartJSSerieDefinition.None && i.PivotPosition == PivotPosition.Data);
            }
        }

        /// <summary>
        /// True if the model has a Plotly serie
        /// </summary>
        [XmlIgnore]
        public bool HasPlotlySerie
        {
            get
            {
                return Elements.Exists(i => i.PlotlySerie != PlotlySerieDefinition.None && i.PivotPosition == PivotPosition.Data);
            }
        }

        /// <summary>
        /// True if the model has a Chart ScottPlot serie
        /// </summary>
        [XmlIgnore]
        public bool HasScottPlotSerie
        {
            get
            {
                return Elements.Exists(i => i.ScottPlotSerie != ScottPlotSerieDefinition.None && i.PivotPosition == PivotPosition.Data);
            }
        }

        /// <summary>
        /// True if the model has totals
        /// </summary>
        [XmlIgnore]
        public bool HasTotals
        {
            get
            {
                return Elements.Exists(i => (i.PivotPosition == PivotPosition.Data && i.ShowTotal != ShowTotal.No) || (i.PivotPosition == PivotPosition.Row && i.HasColumnTotal));
            }
        }

        /// <summary>
        /// True if the model has cell script defined for one of its element
        /// </summary>
        [XmlIgnore]
        public bool HasCellScript
        {
            get
            {
                return Elements.Exists(i => !string.IsNullOrWhiteSpace(i.CellScript));
            }
        }

        /// <summary>
        /// Elements selected for the model
        /// </summary>
        public List<ReportElement> Elements { get; set; } = new List<ReportElement>();
        /// <summary>
        /// Xml serialization helper: serialize Elements only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeElements() { return Elements.Count > 0; }

        /// <summary>
        /// List of elements per position
        /// </summary>
        public IEnumerable<ReportElement> GetElements(PivotPosition position)
        {
            return Elements.Where(i => i.PivotPosition == position);
        }

        /// <summary>
        /// List of elements per type of axis
        /// </summary>
        public IEnumerable<ReportElement> GetXElements(AxisType xAxisType)
        {
            return Elements.Where(i => i.XAxisType == xAxisType && (i.PivotPosition == PivotPosition.Row || i.PivotPosition == PivotPosition.Column) && (i.SerieDefinition == SerieDefinition.Axis));
        }

        /// <summary>
        /// List of splitter elements per axis type
        /// </summary>
        public IEnumerable<ReportElement> GetSplitterElements(AxisType xAxisType)
        {
            return Elements.Where(i => ((i.XAxisType == xAxisType && i.SerieDefinition == SerieDefinition.Splitter) || i.SerieDefinition == SerieDefinition.SplitterBoth) && (i.PivotPosition == PivotPosition.Row || i.PivotPosition == PivotPosition.Column));
        }

        /// <summary>
        /// Force sort orders on Page elements
        /// </summary>
        public void CheckSortOrders()
        {
            for (int i = 0; i < GetElements(PivotPosition.Page).Count(); i++)
            {
                var element = GetElements(PivotPosition.Page).ElementAt(i);
                if (string.IsNullOrEmpty(element.SortOrder) || element.SortOrder == ReportElement.kNoSortKeyword) element.SortOrder = string.Format("{0} Ascendant", i + 1);
            }
        }

        //Restrictions
        private string _restriction;
        /// <summary>
        /// The restriction text of the model
        /// </summary>
        public string Restriction
        {
            get { return string.IsNullOrEmpty(_restriction) ? "" : _restriction; }
            set { _restriction = value; }
        }
        /// <summary>
        /// Xml serialization helper: serialize Restriction only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeRestriction() { return !string.IsNullOrEmpty(_restriction); }

        /// <summary>
        /// List of restrictions of the model
        /// </summary>
        public List<ReportRestriction> Restrictions { get; set; } = new List<ReportRestriction>();
        /// <summary>
        /// Xml serialization helper: serialize Restrictions only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeRestrictions() { return Restrictions.Count > 0; }


        //Aggregate Restrictions
        private string _aggregateRestriction;
        /// <summary>
        /// The aggregate restriction text of the model
        /// </summary>
        public string AggregateRestriction
        {
            get { return string.IsNullOrEmpty(_aggregateRestriction) ? "" : _aggregateRestriction; }
            set { _aggregateRestriction = value; }
        }
        /// <summary>
        /// Xml serialization helper: serialize AggregateRestriction only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeAggregateRestriction() { return !string.IsNullOrEmpty(_aggregateRestriction); }

        /// <summary>
        /// List of aggregate restrictions of the model
        /// </summary>
        public List<ReportRestriction> AggregateRestrictions { get; set; } = new List<ReportRestriction>();
        /// <summary>
        /// Xml serialization helper: serialize AggregateRestrictions only if not empty
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeAggregateRestrictions() { return AggregateRestrictions.Count > 0; }

        /// <summary>
        /// Table definition for a SQL Model
        /// </summary>
#if WINDOWS
        [Browsable(false)]
#endif
        public MetaTable Table { get; set; } = null;
        /// <summary>
        /// Xml serialization helper: serialize Table only for a SQL Model
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeTable() { return IsSQLModel; }

        /// <summary>
        /// Initialize the MetaTable for a SQL Model 
        /// </summary>
        public void RefreshMetaTable(bool init)
        {
            if (Table == null)
            {
                Table = MetaTable.Create();
                Table.DynamicColumns = true;
            }

            if (string.IsNullOrEmpty(Table.Alias)) Table.Alias = "Master";

            Table.Source = Source;
            if (!string.IsNullOrEmpty(Table.Sql))
            {
                Table.Model = this;
                Table.Refresh();

                foreach (var col in Table.Columns)
                {
                    col.Category = Name;
                    col.DisplayName = (Table.KeepColumnNames ? col.Name.Trim() : Helper.DBNameToDisplayName(col.Name.Trim()));
                }
                if (init) InitReferences();
            }
        }

        /// <summary>
        /// True is it is a SQL Model (not standard based on the metadata)
        /// </summary>
        public bool IsSQLModel
        {
            get { return Table != null; }
        }

        /// <summary>
        /// True is it is a Model based on a LINQ source
        /// </summary>
        public bool IsLINQ
        {
            get { return Table == null && Source.IsNoSQL; }
        }

        /// <summary>
        /// True is it is a Sub-Model used for a LINQ Query
        /// </summary>
        public bool IsSubModel
        {
            get { return MasterModel != null; }
        }

        /// <summary>
        /// Return true if the restrictions are standards (simple list with AND)
        /// </summary>
        public bool HasStandardRestrictions
        {
            get
            {
                var restrictionText = Restriction;
                foreach (var restr in Restrictions)
                {
                    restrictionText = restrictionText.Replace("[" + restr.GUID + "]", "");
                }
                restrictionText = restrictionText.Replace((IsLINQ ? "&&" : "AND"), "").Trim();
                return restrictionText == "";
            }
        }

        /// <summary>
        /// Return true if the aggregate restrictions are standards (simple list with AND)
        /// </summary>
        public bool HasStandardAggregateRestrictions
        {
            get
            {
                var restrictionText = AggregateRestriction;
                foreach (var restr in AggregateRestrictions)
                {
                    restrictionText = restrictionText.Replace("[" + restr.GUID + "]", "");
                }
                restrictionText = restrictionText.Replace((IsLINQ ? "&&" : "AND"), "").Trim();
                return restrictionText == "";
            }
        }

        /// <summary>
        /// SELECT Sql used for the model
        /// </summary>
        [XmlIgnore]
        [SealCode(ReportCodeLevel.Sql)]
        public string Sql { get; set; }
        /// <summary>
        /// Xml serialization helper: serialize Sql only for a SQL Model
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSql() { return IsSQLModel; }

        /// <summary>
        /// LINQ SELECT used for the model
        /// </summary>
        [XmlIgnore]
        public string LINQSelect;

        /// <summary>
        /// Default LINQ Load Script used for the model
        /// </summary>
        [XmlIgnore]
        public string LINQLoadScript
        {
            get
            {
                return string.Format(@"@using System.Data
@{{
ReportModel model = Model;

//Query
var query =
{0};

//LINQ Query Script
{1}

model.ResultTable = query2.CopyToDataTable2();
}}
", LINQSelect, string.IsNullOrEmpty(LINQQueryScript) ? DefaultLINQScriptTemplate : LINQQueryScript);
            }
        }


        /// <summary>
        /// List of tables involved in the model
        /// </summary>
        [XmlIgnore]
        public List<MetaTable> FromTables { get; private set; }

        private List<MetaTable> AdditionalFromTables = new List<MetaTable>();

        /// <summary>
        /// Display text for the restrictions of the model
        /// </summary>
        [XmlIgnore]
        public string RestrictionText;

        /// <summary>
        /// Execution date of the model
        /// </summary>
        [XmlIgnore]
        public DateTime ExecutionDate;

        /// <summary>
        /// Execution duration of the model
        /// </summary>
        [XmlIgnore]
        public int ExecutionDuration;

        /// <summary>
        /// Result DataTable got from the SQL query
        /// </summary>
        [XmlIgnore]
        public DataTable ResultTable;

        /// <summary>
        /// True if the query of the model (or of one of its LINQ sub-models) reached the 'Maximum rows loaded' of its connection: the result is partial
        /// </summary>
        [XmlIgnore]
        public bool MaxRowsReached;

        /// <summary>
        /// Maximum rows loaded by the connection when MaxRowsReached is true
        /// </summary>
        [XmlIgnore]
        public int MaxRowsLimit;

        /// <summary>
        /// True if MaxRowsReached comes from the 'Maximum number of records' of the model (and not from the 'Maximum rows loaded' of the connection)
        /// </summary>
        [XmlIgnore]
        public bool MaxRowsOfModel;

        /// <summary>
        /// ORDER BY clause of the SQL executed (without the ORDER BY keyword and the comment), null if the SQL has no ORDER BY (e.g. a SqlOrderBy set to a comment)
        /// </summary>
        [XmlIgnore]
        public string SqlOrderByClause
        {
            get
            {
                if (Source == null || Source.IsNoSQL || string.IsNullOrEmpty(Sql)) return null;
                //Last ORDER BY at the start of a line: the one of the main query
                var match = System.Text.RegularExpressions.Regex.Matches(Sql, @"^\s*ORDER\s+BY\s+(.*)$", System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase).LastOrDefault();
                if (match == null) return null;
                var clause = match.Groups[1].Value;
                var comment = clause.IndexOf("--");
                if (comment >= 0) clause = clause.Substring(0, comment);
                clause = clause.Trim();
                return string.IsNullOrEmpty(clause) ? null : clause;
            }
        }

        /// <summary>
        /// When the result is partial (MaxRowsReached) and the SQL is sorted: the order of the rows loaded, with the names of the elements (e.g. 'Year (descending)'), null otherwise.
        /// The rows loaded are then the first ones in this order, and not an arbitrary part of the data.
        /// An expression of the ORDER BY is named by the first column found inside (e.g. 'coalesce(a.year, 0) DESC' gives 'Year (descending)'), a term without known column is not cited (the SQL is never shown),
        /// and empty if no term is recognized (sorted, but the order cannot be named).
        /// </summary>
        [XmlIgnore]
        public string MaxRowsOrderBy
        {
            get
            {
                if (!MaxRowsReached) return null;
                try
                {
                    var clause = SqlOrderByClause;
                    if (clause == null) return null;
                    var result = new List<string>();
                    string lastName = null;
                    foreach (var part in splitSqlList(clause))
                    {
                        var expression = part.Trim();
                        var descending = false;
                        var nulls = System.Text.RegularExpressions.Regex.Match(expression, @"\s+NULLS\s+(FIRST|LAST)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (nulls.Success) expression = expression.Substring(0, nulls.Index).Trim();
                        var direction = System.Text.RegularExpressions.Regex.Match(expression, @"\s+(ASC|DESC)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (direction.Success)
                        {
                            descending = direction.Groups[1].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
                            expression = expression.Substring(0, direction.Index).Trim();
                        }
                        if (string.IsNullOrEmpty(expression)) continue;

                        string label = null;
                        bool same(string sql) => !string.IsNullOrEmpty(sql) && string.Equals(sql.Trim(), expression, StringComparison.OrdinalIgnoreCase);
                        //Position of a column inside an expression (e.g. 'a.name' in '(a.name !~ '^x')' or 'sum(a.amount)'), as a whole identifier: -1 if not found
                        int position(string sql)
                        {
                            if (string.IsNullOrWhiteSpace(sql)) return -1;
                            var match = System.Text.RegularExpressions.Regex.Match(expression, @"(?<![\w.""\]])" + System.Text.RegularExpressions.Regex.Escape(sql.Trim()) + @"(?![\w.""\[])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            return match.Success ? match.Index : -1;
                        }
                        int first(params string[] sqls) => sqls.Select(i => position(i)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
                        var element = Elements.FirstOrDefault(i => same(i.SQLColumn) || same(i.SQLColumnName) || same(i.MetaColumn?.Name));
                        MetaColumn column = null;
                        if (element == null) column = Source.MetaData.Tables.SelectMany(i => i.Columns).FirstOrDefault(i => same(i.Name));
                        if (element == null && column == null)
                        {
                            //An expression on a column (e.g. 'coalesce(a.year, 0)', 'a.year::text'): named by the first column found inside, the SQL is never shown
                            element = Elements.Select(i => new { Element = i, Position = first(i.SQLColumn, i.MetaColumn?.Name) }).Where(i => i.Position >= 0).OrderBy(i => i.Position).FirstOrDefault()?.Element;
                            if (element == null) column = Source.MetaData.Tables.SelectMany(i => i.Columns).Select(i => new { Column = i, Position = position(i.Name) }).Where(i => i.Position >= 0).OrderBy(i => i.Position).FirstOrDefault()?.Column;
                        }
                        //An element with an enumerated list is read in the order of its identifiers but displayed by its labels (e.g. the 5 000 first INSEE codes shown by commune name)
                        //Said only when the identifiers differ from the labels (not for a list of years: '2025' shown '2025')
                        if (element != null) label = element.DisplayNameElTranslated + (element.IsEnum && element.EnumEL.Values.Any(i => i.Id != i.DisplayValue) ? $" ({Report.Translate("by code")})" : "");
                        else if (column != null) label = Report.Repository.TranslateColumn(column);
                        else continue; //No column recognized (e.g. random()): not cited
                        label = descending ? $"{label} ({Report.Translate("descending")})" : label;
                        //The same element sorted twice in a row (e.g. 'names starting with a letter first, then by name'): cited once, with the direction of the first term
                        var name = element?.DisplayNameElTranslated ?? label;
                        if (result.Count > 0 && lastName == name) continue;
                        lastName = name;
                        result.Add(label);
                    }
                    //Sorted by the SQL but no term recognized: empty (the order exists but cannot be named), null is kept for an unsorted SQL
                    return string.Join(", ", result);
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Elements having an explicit sort order (e.g. '1 Descendant', not the automatic sort), in the order of the sort
        /// </summary>
        [XmlIgnore]
        public List<ReportElement> ExplicitSortElements
        {
            get
            {
                int number(ReportElement e) => int.TryParse((e.SortOrder ?? "").Split(' ')[0], out int n) ? n : -1;
                return Elements.Where(i => i.PivotPosition != PivotPosition.Hidden && number(i) >= 0).OrderBy(i => number(i)).ToList();
            }
        }

        /// <summary>
        /// Row, Column and Data elements in the order of the sort really applied (see buildOrderClause): Row elements first, then
        /// Column, then Data, each position by its sort number ('1 Descendant'), its automatic sorts after ('100 Ascendant'...),
        /// one element per SQL column
        /// </summary>
        List<ReportElement> appliedSortElements
        {
            get
            {
                var result = new List<ReportElement>();
                foreach (var position in new[] { PivotPosition.Row, PivotPosition.Column, PivotPosition.Data })
                {
                    var elements = GetElements(position).ToList();
                    int key(ReportElement e) => int.TryParse((e.SortOrder ?? "").Split(' ')[0], out int n) ? n : 100 + elements.IndexOf(e);
                    foreach (var element in elements.Where(i => i.IsSorted).OrderBy(i => key(i)))
                    {
                        if (!result.Exists(i => i.SQLColumn == element.SQLColumn)) result.Add(element);
                    }
                }
                return result;
            }
        }

        static bool isAutomaticSort(ReportElement e) => e.SortOrder == ReportElement.kAutomaticAscSortKeyword || e.SortOrder == ReportElement.kAutomaticDescSortKeyword;

        /// <summary>
        /// Elements whose sort is shown in the headers of a data table, in the order of the sort really applied (Row elements before
        /// Column and Data elements, whatever their sort numbers): the elements sorted until the first Row or Column element sorted
        /// automatically included (the following ones only break the ties); an automatic sort of a Data element is not shown
        /// </summary>
        [XmlIgnore]
        public List<ReportElement> ReportSortElements
        {
            get
            {
                var result = new List<ReportElement>();
                foreach (var element in appliedSortElements)
                {
                    if (isAutomaticSort(element))
                    {
                        if (element.PivotPosition != PivotPosition.Data) result.Add(element);
                        break;
                    }
                    result.Add(element);
                }
                return result;
            }
        }

        /// <summary>
        /// Warning when the explicit sort of a Data element (e.g. '1 Descendant') is preceded by the automatic sort of a Row element:
        /// the rows are then sorted by the Row element first, not by the Data element. Null if there is nothing to say (also for
        /// a model with Column elements, whose Data elements cannot sort the rows)
        /// </summary>
        [XmlIgnore]
        public string SortWarning
        {
            get
            {
                if (GetElements(PivotPosition.Column).Any()) return null;
                var applied = appliedSortElements;
                var data = applied.FirstOrDefault(i => i.PivotPosition == PivotPosition.Data && !isAutomaticSort(i));
                if (data == null) return null;
                var automatic = applied.Take(applied.IndexOf(data)).Where(i => i.PivotPosition == PivotPosition.Row && isAutomaticSort(i)).ToList();
                if (automatic.Count == 0) return null;
                var names = string.Join(", ", automatic.Select(i => $"'{i.DisplayNameEl}'"));
                return $"the sort of '{data.DisplayNameEl}' ({data.SortOrder}) applies only after the automatic sort of {names}: Row elements are sorted before Data elements. Set the sort order of {names} to '{ReportElement.kNoSortKeyword}' to sort the rows by '{data.DisplayNameEl}'.";
            }
        }

        /// <summary>
        /// Html of the icon showing the sort of the report on an element in the header of a data table (arrow, and rank when several elements are sorted), empty if the element is not one of the ReportSortElements
        /// </summary>
        public string GetReportSortIcon(ReportElement element)
        {
            if (element == null) return "";
            var sorted = ReportSortElements;
            var rank = sorted.IndexOf(element);
            if (rank < 0) return "";
            var descending = (element.SortOrder ?? "").Contains(ReportElement.kDescendantSortKeyword) || element.SortOrder == ReportElement.kAutomaticDescSortKeyword;
            var title = sorted.Count > 1 ? Report.Translate(descending ? "Sort descending (position {0})" : "Sort ascending (position {0})", rank + 1) : Report.Translate(descending ? "Sort descending" : "Sort ascending");
            return $"<span class='report_sort_icon text-body-secondary small ms-1 text-nowrap' title='{System.Net.WebUtility.HtmlEncode(title)}'><span class='fa-solid fa-arrow-{(descending ? "down" : "up")}-long' aria-hidden='true'></span>{(sorted.Count > 1 ? (rank + 1).ToString() : "")}</span>";
        }

        /// <summary>
        /// Items of a SQL list separated by commas, the commas between parentheses or quotes excluded (e.g. 'coalesce(a,b) DESC, c')
        /// </summary>
        static List<string> splitSqlList(string sql)
        {
            var result = new List<string>();
            int depth = 0, start = 0;
            char quote = '\0';
            for (int i = 0; i < sql.Length; i++)
            {
                var c = sql[i];
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c == '\'' || c == '"') quote = c;
                else if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ',' && depth == 0)
                {
                    result.Add(sql.Substring(start, i - start));
                    start = i + 1;
                }
            }
            result.Add(sql.Substring(start));
            return result;
        }

        /// <summary>
        /// Message telling that the result is partial (MaxRowsReached): rows loaded, limit reached and order of the rows, translated. Null if the result is complete.
        /// </summary>
        [XmlIgnore]
        public string MaxRowsMessage
        {
            get
            {
                if (!MaxRowsReached) return null;
                var limit = MaxRowsLimit.ToString("N0", Report.ExecutionView.CultureInfo);
                var reason = Report.Translate(MaxRowsOfModel ? "maximum of the report" : "limit of your access");
                var order = MaxRowsOrderBy;
                var result = order == "" ? Report.Translate("Only the first {0} rows in the order of the report are displayed ({1}).", limit, reason)
                    : order != null ? Report.Translate("Only the first {0} rows by {1} are displayed ({2}).", limit, order, reason)
                    : Report.Translate("Only {0} rows are displayed ({1}): an arbitrary part of the data, sorted after reading, the first rows are not the first ones of the complete result.", limit, reason);
                return result + " " + Report.Translate("Refine the criteria to get the complete result: the totals, the charts and the map only cover the rows displayed.");
            }
        }

        /// <summary>
        /// Result DataTable got from the SQL query with the original column names and without hidden columns
        /// </summary>
        [XmlIgnore]
        public DataTable ResultTableTranslated
        {
            get
            {
                DataTable result = null;
                if (ResultTable != null)
                {
                    int cnt = 0;
                    result = ResultTable.Copy();
                    foreach (var el in Elements)
                    {
                        if (el.IsForNavigation) result.Columns.Remove(el.SQLColumnName);
                        else
                        {
                            var col = result.Columns[el.SQLColumnName];
                            if (col != null)
                            {
                                var colNames = new List<string>();
                                foreach (DataColumn c in result.Columns) colNames.Add(c.ColumnName);

                                col.ColumnName = Helper.GetUniqueName(el.DisplayNameElTranslated, colNames);
                                col.SetOrdinal(cnt++);
                                //Element of the column: format and role used by the Json of the AI (GetResultTableTranslatedJson)
                                col.ExtendedProperties[kElementProperty] = el;
                            }
                        }
                    }
                    result.TableName = Name;
                }
                return result;
            }
        }

        /// <summary>
        /// Json string for the result table with an additional Json containing aggregation
        /// </summary>
        [XmlIgnore]
        public (string, string) ResultTableTranslatedJson
        {
            get { return GetResultTableTranslatedJson(); }
        }

        /// <summary>
        /// Median of a list of values having at least one value: middle value, or average of the 2 middle values for an even count
        /// </summary>
        public static decimal GetMedian(List<decimal> values)
        {
            var sorted = values.OrderBy(i => i).ToList();
            var middle = sorted.Count / 2;
            return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
        }

        /// <summary>
        /// Key of the ExtendedProperties of a column of ResultTableTranslated holding its ReportElement
        /// </summary>
        public const string kElementProperty = "ReportElement";

        /// <summary>
        /// Number of decimals shown by a numeric .NET format (N2, F0, P1, 0.00, #,##0.0 %...), a percentage keeping 2 more decimals as its value is a fraction. Null if unknown.
        /// </summary>
        public static int? GetFormatDecimals(string format)
        {
            if (string.IsNullOrWhiteSpace(format)) return null;
            format = format.Trim();
            var standard = System.Text.RegularExpressions.Regex.Match(format, @"^([NnFfCcPpDd])(\d{0,2})$");
            if (standard.Success)
            {
                var letter = char.ToUpperInvariant(standard.Groups[1].Value[0]);
                if (letter == 'D') return 0;
                int digits = standard.Groups[2].Value.Length > 0 ? int.Parse(standard.Groups[2].Value) : 2;
                return letter == 'P' ? digits + 2 : digits;
            }
            //Custom format: first section only
            var section = format.Split(';')[0];
            if (!System.Text.RegularExpressions.Regex.IsMatch(section, @"[0#]")) return null;
            var point = section.IndexOf('.');
            int decimals = 0;
            if (point >= 0) decimals = section.Substring(point + 1).TakeWhile(c => c == '0' || c == '#' || c == ',').Count(c => c == '0' || c == '#');
            if (section.Contains('%')) decimals += 2;
            return decimals;
        }

        /// <summary>
        /// Value of a numeric cell for the Json of the AI: rounded to the decimals of the format of the element (4 by default), written without decimal when it is an integer (e.g. 41 and not 41.0)
        /// </summary>
        static object jsonNumber(object value, int decimals)
        {
            decimal number;
            if (value is double d) { if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d) > 7.9e27) return value; number = (decimal)d; }
            else if (value is float f) { if (float.IsNaN(f) || float.IsInfinity(f)) return value; number = (decimal)f; }
            else if (value is decimal m) number = m;
            else return value;
            number = Math.Round(number, Math.Min(decimals, 28), MidpointRounding.AwayFromZero);
            if (number == Math.Truncate(number) && Math.Abs(number) < long.MaxValue) return (long)number;
            return number / 1.0000000000000000000000000000m; //removes the trailing zeros
        }

        /// <summary>
        /// Json string for the result table with an additional Json containing aggregation.
        /// The numbers are rounded to the decimals of the format of their element. The aggregates depend on the role of the column, given by the metadata of its element:
        /// no sum for a dimension (a year, a code), an average, a minimum, a maximum, a percentage or an element whose total is not a sum, nor for a latitude or a longitude;
        /// the sum of an element whose total covers all the rows of a complete result (not one total per row of a cross table, not a partial result) is flagged 'total_shown'.
        /// When <paramref name="maxRows"/> is positive, only the first <paramref name="maxRows"/> rows are
        /// serialized (the aggregation Json still covers all rows) — use it to bound the payload when the
        /// result is sent to an AI model.
        /// </summary>
        public (string, string) GetResultTableTranslatedJson(int maxRows = 0)
        {
            {
                var dt = ResultTableTranslated;
                if (dt == null)
                {
                    return (JsonConvert.SerializeObject(new { table = new { row_count = 0 }, cols = new string[0], rows = new object[0], aggregates = new { } }, Formatting.None), "");
                }

                bool isPercentage(ReportElement element)
                {
                    try
                    {
                        var format = element.FormatEl ?? "";
                        return format.Contains('%') || System.Text.RegularExpressions.Regex.IsMatch(format.Trim(), @"^[Pp]\d{0,2}$");
                    }
                    catch { return false; }
                }
                //A numeric dimension written without thousands separator (a year, a code, an identifier: 2025 and not 2,025); a quantity in a list (e.g. a population in Row) keeps its sum
                bool isDimension(ReportElement element)
                {
                    if (element.PivotPosition != PivotPosition.Page && element.PivotPosition != PivotPosition.Row && element.PivotPosition != PivotPosition.Column) return false;
                    try
                    {
                        var format = (element.FormatEl ?? "").Trim();
                        if (System.Text.RegularExpressions.Regex.IsMatch(format, @"^[NnCcPp]\d{0,2}$")) return false;
                        var section = format.Split(';')[0];
                        var point = section.IndexOf('.');
                        return !(point >= 0 ? section.Substring(0, point) : section).Contains(',') && GetFormatDecimals(format) == 0;
                    }
                    catch { return false; }
                }
                //A latitude or a longitude (as for the Map view, recognized by the name of the column): a position, neither a sum nor an average
                bool isCoordinate(string columnName)
                {
                    return System.Text.RegularExpressions.Regex.IsMatch((columnName ?? "").ToLowerInvariant(), @"\b(latitude|longitude|lat|lon|lng)\b");
                }
                //The total defined on the element (Show total) tells how its values are aggregated: a total other than a sum (e.g. an average) means that the values cannot be added
                bool hasTotal(ReportElement element) => element != null && element.ShowTotal != ShowTotal.No;
                bool totalNotSum(ReportElement element) => hasTotal(element) && element.TotalAggregateFunction != AggregateFunction.Sum;
                //The sum of all the rows of the result is shown by the report only if a total of the element covers every row:
                //a total for the rows of a table without column dimension (or the reverse), or the grand total of a cross table; never with page dimensions (one table per page).
                //E.g. a stock per year (years in rows, categories in columns) with totals for the rows only shows one total per year, not the sum of all the years.
                //A partial result (maximum rows reached) is never flagged: its sum covers only the rows loaded, not the data selected by the restrictions.
                bool grandTotalShown(ReportElement element)
                {
                    if (!hasTotal(element) || totalNotSum(element)) return false;
                    if (MaxRowsReached) return false;
                    if (Elements.Any(i => i.PivotPosition == PivotPosition.Page)) return false;
                    if (element.ShowTotal == ShowTotal.RowColumn) return true;
                    var hasColumns = Elements.Any(i => i.PivotPosition == PivotPosition.Column);
                    var hasRows = Elements.Any(i => i.PivotPosition == PivotPosition.Row && i != element);
                    return (element.ShowTotal == ShowTotal.Column && !hasColumns) || (element.ShowTotal == ShowTotal.Row && !hasRows);
                }
                int decimalsOf(DataColumn column)
                {
                    if (column.DataType != typeof(decimal) && column.DataType != typeof(double) && column.DataType != typeof(float)) return 0;
                    try
                    {
                        if (column.ExtendedProperties[kElementProperty] is ReportElement element && element.IsNumeric) return GetFormatDecimals(element.FormatEl) ?? 4;
                    }
                    catch { }
                    return 4;
                }
                var columnDecimals = dt.Columns.Cast<DataColumn>().Select(i => decimalsOf(i)).ToArray();


                var aggregates = new Dictionary<string, object>();
                foreach (DataColumn c in dt.Columns)
                {
                    var nonNull = dt.AsEnumerable()
                                    .Where(r => r[c] != DBNull.Value)
                                    .Select(r => r[c])
                                    .ToList();
                    if (nonNull.Count == 0) continue;

                    // ----- Numeric -----
                    if (c.DataType == typeof(decimal) || c.DataType == typeof(double) ||
                        c.DataType == typeof(float) || c.DataType == typeof(int) ||
                        c.DataType == typeof(long) || c.DataType == typeof(short))
                    {
                        var vals = nonNull.Select(v => Convert.ToDecimal(v)).ToList();
                        var el = c.ExtendedProperties[kElementProperty] as ReportElement;
                        int decimals = columnDecimals[c.Ordinal];
                        int avgDecimals = Math.Max(decimals, 2);
                        if (el != null && isDimension(el))
                        {
                            //Dimension (a year, a code, an identifier): a sum or an average has no meaning
                            aggregates[c.ColumnName] = new
                            {
                                type = "number",
                                role = "dimension",
                                min = jsonNumber(vals.Min(), decimals),
                                max = jsonNumber(vals.Max(), decimals),
                                distinct = vals.Distinct().Count(),
                                count = vals.Count
                            };
                        }
                        else if (isCoordinate(c.ColumnName))
                        {
                            //Latitude, longitude: a position, neither a sum nor an average
                            aggregates[c.ColumnName] = new
                            {
                                type = "number",
                                role = "coordinate",
                                min = jsonNumber(vals.Min(), decimals),
                                max = jsonNumber(vals.Max(), decimals),
                                count = vals.Count
                            };
                        }
                        else if (el != null && grandTotalShown(el))
                        {
                            //Sum shown as the total of the element in the report: the total defined on the element prevails over its aggregate (e.g. the maximum per notice of an amount repeated on several places, summed in the total)
                            aggregates[c.ColumnName] = new
                            {
                                type = "number",
                                sum = jsonNumber(vals.Sum(), decimals),
                                total_shown = true,
                                avg = jsonNumber(vals.Average(), avgDecimals),
                                median = jsonNumber(GetMedian(vals), avgDecimals),
                                min = jsonNumber(vals.Min(), decimals),
                                max = jsonNumber(vals.Max(), decimals),
                                count = vals.Count
                            };
                        }
                        else if (el != null && (el.AggregateFunction == AggregateFunction.Avg || el.AggregateFunction == AggregateFunction.Min || el.AggregateFunction == AggregateFunction.Max || isPercentage(el) || totalNotSum(el)))
                        {
                            //Average, minimum, maximum, percentage, or a total other than a sum: the values cannot be added
                            aggregates[c.ColumnName] = new
                            {
                                type = "number",
                                role = isPercentage(el) ? "percentage"
                                    : el.AggregateFunction != AggregateFunction.Sum && el.AggregateFunction != AggregateFunction.Count ? el.AggregateFunction.ToString().ToLowerInvariant()
                                    : "total " + el.TotalAggregateFunction.ToString().ToLowerInvariant(),
                                avg = jsonNumber(vals.Average(), avgDecimals),
                                median = jsonNumber(GetMedian(vals), avgDecimals),
                                min = jsonNumber(vals.Min(), decimals),
                                max = jsonNumber(vals.Max(), decimals),
                                count = vals.Count
                            };
                        }
                        else
                        {
                            aggregates[c.ColumnName] = new
                            {
                                type = "number",
                                sum = jsonNumber(vals.Sum(), decimals),
                                avg = jsonNumber(vals.Average(), avgDecimals),
                                median = jsonNumber(GetMedian(vals), avgDecimals),
                                min = jsonNumber(vals.Min(), decimals),
                                max = jsonNumber(vals.Max(), decimals),
                                count = vals.Count
                            };
                        }
                    }
                    // ----- Date / DateTime -----
                    else if (c.DataType == typeof(DateTime))
                    {
                        var vals = nonNull.Cast<DateTime>().ToList();
                        var min = vals.Min();
                        var max = vals.Max();
                        var span = max - min;

                        aggregates[c.ColumnName] = new
                        {
                            type = "date",
                            min = min,            // serialized as ISO 8601 by Newtonsoft, like the rows
                            max = max,
                            span_days = (int)span.TotalDays,
                            span_months = (int)Math.Round(span.TotalDays / 30.4375),
                            distinct_days = vals.Select(v => v.Date).Distinct().Count(),
                            distinct_months = vals.Select(v => new { v.Year, v.Month }).Distinct().Count(),
                            distinct_years = vals.Select(v => v.Year).Distinct().Count(),
                            count = vals.Count
                        };
                    }
                    // ----- Text -----
                    else if (c.DataType == typeof(string))
                    {
                        var vals = nonNull.Cast<string>().ToList();
                        aggregates[c.ColumnName] = new
                        {
                            type = "text",
                            count = vals.Count,
                            distinct = vals.Distinct().Count(),
                            top = vals.GroupBy(v => v)
                                           .OrderByDescending(g => g.Count())
                                           .Take(3)
                                           .Select(g => new { value = g.Key, count = g.Count() })
                                           .ToArray()
                        };
                    }
                }

                var tableAgg = new
                {
                    row_count = dt.Rows.Count,
                    non_empty_rows = dt.AsEnumerable()
                                      .Count(r => r.ItemArray.Any(v => v != DBNull.Value))
                };

                string aggJson = JsonConvert.SerializeObject(
                                        new { table = tableAgg, columns = aggregates },
                                        Formatting.None);

                var cols = dt.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray();
                var rowsEnumerable = dt.AsEnumerable()
                             .Select(r => r.ItemArray
                                           .Select((v, i) => v == DBNull.Value ? null : jsonNumber(v, columnDecimals[i]))
                                           .ToArray());

                string tableJson;
                if (maxRows > 0 && dt.Rows.Count > maxRows)
                {
                    tableJson = JsonConvert.SerializeObject(new
                    {
                        cols,
                        row_count = dt.Rows.Count,
                        rows_shown = maxRows,
                        //A partial result (maximum rows reached): the aggregates cover the rows loaded, not the complete result
                        note = MaxRowsReached
                            ? $"Result truncated: showing the first {maxRows} of the {dt.Rows.Count} rows loaded. The aggregates cover these {dt.Rows.Count} rows only, not the complete result (maximum number of rows reached). Add restrictions to the report to reduce the result set."
                            : $"Result truncated: showing the first {maxRows} of {dt.Rows.Count} rows. The aggregates cover all rows. Add restrictions to the report to reduce the result set.",
                        rows = rowsEnumerable.Take(maxRows).ToArray()
                    }, Formatting.None);
                }
                else
                {
                    tableJson = JsonConvert.SerializeObject(new
                    {
                        cols,
                        rows = rowsEnumerable.ToArray()
                    }, Formatting.None);
                }

                return (tableJson, aggJson);
            }
        }

        /// <summary>
        /// Progression in percentage of the model processing
        /// </summary>
        [XmlIgnore]
        public int Progression = 0;

        /// <summary>
        /// Summary Table generated after the model execution (only if Page element are defined in the model)
        /// </summary>
        [XmlIgnore]
        public ResultTable SummaryTable;

        /// <summary>
        /// List of Pages generated after the model execution (one page per Page element values)
        /// </summary>
        [XmlIgnore]
        public List<ResultPage> Pages = new List<ResultPage>();

        /// <summary>
        /// Error messages during execution
        /// </summary>
        [XmlIgnore]
        public string ExecutionError = "";

        //Execution for charts
        /// <summary>
        /// True if chart is numeric axis
        /// </summary>
        [XmlIgnore]
        public bool ExecChartIsNumericAxis;

        /// <summary>
        /// True if chart is date time axis
        /// </summary>
        [XmlIgnore]
        public bool ExecChartIsDateTimeAxis;

        /// <summary>
        /// True if chart primary axis is date time
        /// </summary>
        [XmlIgnore]
        public bool ExecAxisPrimaryYIsDateTime;

        /// <summary>
        /// True if chart secondary axis is date time
        /// </summary>
        [XmlIgnore]
        public bool ExecAxisSecondaryYIsDateTime;

        /// <summary>
        /// Format for D3 primary chart axis
        /// </summary>
        [XmlIgnore]
        public string ExecD3PrimaryYAxisFormat;

        /// <summary>
        /// Format for D3 secondary chart axis
        /// </summary>
        [XmlIgnore]
        public string ExecD3SecondaryYAxisFormat;

        /// <summary>
        /// Format for D3 chart X axis
        /// </summary>
        [XmlIgnore]
        public string ExecD3XAxisFormat;

        /// <summary>
        /// Format for Moment JS chart X axis
        /// </summary>
        [XmlIgnore]
        public string ExecMomentJSXAxisFormat;

        /// <summary>
        /// Format for Date FNS chart X axis
        /// </summary>
        [XmlIgnore]
        public string ExecDateFnsXAxisFormat;

        /// <summary>
        /// ECharts chart type
        /// </summary>
        [XmlIgnore]
        public string ExecEChartsChartType;

        /// <summary>
        /// Plotly chart type
        /// </summary>
        [XmlIgnore]
        public string ExecPlotlyChartType;

        /// <summary>
        /// Chart JS type
        /// </summary>
        [XmlIgnore]
        public string ExecChartJSType;

        /// <summary>
        /// True if the source result table has been loaded
        /// </summary>
        [XmlIgnore]
        public bool ExecResultTableLoaded = false;

        /// <summary>
        /// True if the result pages have been built
        /// </summary>
        [XmlIgnore]
        public bool ExecResultPagesBuilt = false;

        /// <summary>
        /// Check ECharts Chart and set the ExecEChartsChartType property
        /// </summary>
        public void CheckEChartsChartIntegrity()
        {
            if (string.IsNullOrEmpty(ExecEChartsChartType) && HasEChartsSerie)
            {
                //Pie, Scatter and Radar cannot be mixed with another type
                if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie == EChartsSerieDefinition.Pie))
                {
                    if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie != EChartsSerieDefinition.None && i.EChartsSerie != EChartsSerieDefinition.Pie)) throw new Exception("Invalid chart configuration: Cannot mix ECharts Pie Serie with another type.");
                    ExecEChartsChartType = "pie";
                }
                else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie == EChartsSerieDefinition.Scatter))
                {
                    if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie != EChartsSerieDefinition.None && i.EChartsSerie != EChartsSerieDefinition.Scatter)) throw new Exception("Invalid chart configuration: Cannot mix ECharts Scatter Serie with another type.");
                    ExecEChartsChartType = "scatter";
                }
                else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie == EChartsSerieDefinition.Radar))
                {
                    if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie != EChartsSerieDefinition.None && i.EChartsSerie != EChartsSerieDefinition.Radar)) throw new Exception("Invalid chart configuration: Cannot mix ECharts Radar Serie with another type.");
                    ExecEChartsChartType = "radar";
                }
                else
                {
                    //Line, Area and Bar can be combined: a single type is kept if homogeneous, otherwise the chart is a "mixed" cartesian chart.
                    //Bar orientation (horizontal) and stacking are handled in the view via the echarts_bar_horizontal / echarts_bar_stacked flags.
                    var cartesianTypes = Elements.Where(i => i.PivotPosition == PivotPosition.Data && i.EChartsSerie != EChartsSerieDefinition.None).Select(i => i.EChartsSerie).Distinct().ToList();
                    if (cartesianTypes.Count == 1)
                    {
                        switch (cartesianTypes[0])
                        {
                            case EChartsSerieDefinition.Line: ExecEChartsChartType = "line"; break;
                            case EChartsSerieDefinition.Area: ExecEChartsChartType = "area"; break;
                            case EChartsSerieDefinition.Bar: ExecEChartsChartType = "bar"; break;
                        }
                    }
                    else ExecEChartsChartType = "mixed";
                }
            }
        }


        /// <summary>
        /// Check Plotly Chart and set the ExecPlotlyChartType property
        /// </summary>
        public void CheckPlotlyChartIntegrity()
        {
            //Check and choose the right chart
            if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.PlotlySerie == PlotlySerieDefinition.Pie))
            {
                if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.PlotlySerie != PlotlySerieDefinition.None && i.PlotlySerie != PlotlySerieDefinition.Pie)) throw new Exception("Invalid chart configuration: Cannot mix Plotly Pie Serie with another type.");
                ExecPlotlyChartType = "pie";
            }
            else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.PlotlySerie == PlotlySerieDefinition.Scatter))
            {
                ExecPlotlyChartType = "scatter";
            }
            else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.PlotlySerie == PlotlySerieDefinition.Bar))
            {
                ExecPlotlyChartType = "bar";
            }
        }

        /// <summary>
        /// Check ChartJS and set the ExecChartJSType property
        /// </summary>
        public void CheckChartJSIntegrity()
        {
            //Check and choose the right chart
            if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie == ChartJSSerieDefinition.Pie))
            {
                if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie != ChartJSSerieDefinition.None && i.ChartJSSerie != ChartJSSerieDefinition.Pie)) throw new Exception("Invalid chart configuration: Cannot mix Chart JS Pie Serie with another type.");
                ExecChartJSType = "pie";
            }
            else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie == ChartJSSerieDefinition.PolarArea))
            {
                if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie != ChartJSSerieDefinition.None && i.ChartJSSerie != ChartJSSerieDefinition.PolarArea)) throw new Exception("Invalid chart configuration: Cannot mix Chart JS Polar Area Serie with another type.");
                ExecChartJSType = "polarArea";
            }
            else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie == ChartJSSerieDefinition.Radar))
            {
                if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie != ChartJSSerieDefinition.None && i.ChartJSSerie != ChartJSSerieDefinition.Radar)) throw new Exception("Invalid chart configuration: Cannot mix Chart JS Radar Serie with another type.");
                ExecChartJSType = "radar";
            }
            if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie == ChartJSSerieDefinition.Scatter))
            {
                if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie != ChartJSSerieDefinition.None && i.ChartJSSerie != ChartJSSerieDefinition.Scatter)) throw new Exception("Invalid chart configuration: Cannot mix Chart JS Scatter Serie with another type.");
                ExecChartJSType = "scatter";
            }
            else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie == ChartJSSerieDefinition.Bar))
            {
                ExecChartJSType = "bar";
            }
            else if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ChartJSSerie == ChartJSSerieDefinition.Line))
            {
                ExecChartJSType = "line";
            }
        }

        /// <summary>
        /// Check ScottPlot and set the ExecScottPlotChartType property
        /// </summary>
        public void CheckScottPlotChartIntegrity()
        {
            bool hasValueAxis = false;
            foreach (var element in Elements.Where(i => (i.PivotPosition == PivotPosition.Row || i.PivotPosition == PivotPosition.Column) && i.IsSerie))
            {
                if (element.AxisUseValues)
                {
                    if (element.IsNumeric || element.IsDateTime)
                    {
                        hasValueAxis = true;
                        break;
                    }
                }
            }

            //Do not mix scatter and bar if the axis is used as value with 2 different axis
            if (Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ScottPlotSerie == ScottPlotSerieDefinition.Bar)
                && Elements.Exists(i => i.PivotPosition == PivotPosition.Data && i.ScottPlotSerie == ScottPlotSerieDefinition.Scatter)
                && hasValueAxis
                )
            {
                Report.LogMessage("Chart ScottPlot: Setting all elements to scatter");
                foreach (var element in Elements.Where(i => i.PivotPosition == PivotPosition.Data && i.ScottPlotSerie == ScottPlotSerieDefinition.Bar)) element.ScottPlotSerie = ScottPlotSerieDefinition.Scatter;
            }
        }

        /// <summary>
        /// List of restrictions of the model
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionRestrictions
        {
            get
            {
                List<ReportRestriction> result = new List<ReportRestriction>();
                foreach (ReportRestriction restriction in Restrictions.OrderBy(i => i.DisplayOrder))
                {
                    ReportRestriction newRestriction = restriction;
                    if (Report.ForOutput && Report.OutputToExecute.UseCustomRestrictions)
                    {
                        newRestriction = Report.OutputToExecute.Restrictions.FirstOrDefault(i => i.GUID == restriction.GUID);
                        if (newRestriction == null) newRestriction = restriction;
                    }
                    result.Add(newRestriction);
                }

                return result;
            }
        }

        /// <summary>
        /// List of aggregate restrictions of the model
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionAggregateRestrictions
        {
            get
            {
                List<ReportRestriction> result = new List<ReportRestriction>();
                foreach (ReportRestriction restriction in AggregateRestrictions)
                {
                    ReportRestriction newRestriction = restriction;
                    if (Report.ForOutput && Report.OutputToExecute.UseCustomRestrictions)
                    {
                        newRestriction = Report.OutputToExecute.Restrictions.FirstOrDefault(i => i.GUID == restriction.GUID);
                        if (newRestriction == null) newRestriction = restriction;
                    }
                    result.Add(newRestriction);
                }

                return result;
            }
        }

        /// <summary>
        /// List of Common Restrictions of the model
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> ExecutionCommonRestrictions
        {
            get
            {
                List<ReportRestriction> result = new List<ReportRestriction>();
                foreach (ReportRestriction restriction in CommonRestrictions)
                {
                    ReportRestriction newRestriction = restriction;
                    if (Report.ForOutput && Report.OutputToExecute.UseCustomRestrictions)
                    {
                        newRestriction = Report.OutputToExecute.Restrictions.FirstOrDefault(i => i.GUID == restriction.GUID);
                        if (newRestriction == null) newRestriction = restriction;
                    }
                    result.Add(newRestriction);
                }
                return result;
            }
        }


        /// <summary>
        /// List of all restrictions of the model (including aggregate and common restrictions)
        /// </summary>
        [XmlIgnore]
        public List<ReportRestriction> AllExecutionRestrictions
        {
            get
            {
                return ExecutionRestrictions.Union(ExecutionAggregateRestrictions).Union(ExecutionCommonRestrictions).ToList();
            }
        }

        /// <summary>
        /// Full SQL Select generated at execution
        /// </summary>
        [XmlIgnore]
        public string execSelect = "";

        /// <summary>
        /// SELECT Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public StringBuilder execSelectClause = new StringBuilder();

        /// <summary>
        /// CTE Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public string execCTEClause = "";

        /// <summary>
        /// FROM Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public StringBuilder execFromClause = new StringBuilder();

        /// <summary>
        /// WHERE Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public StringBuilder execWhereClause = new StringBuilder();

        /// <summary>
        /// ORDER BY Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public StringBuilder execOrderByClause = new StringBuilder();

        /// <summary>
        /// ORDER BY NAME Clause generated at execution (used for No SQL Source)
        /// </summary>
        [XmlIgnore]
        public StringBuilder execOrderByNameClause = new StringBuilder();

        /// <summary>
        /// GROUP BY Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public StringBuilder execGroupByClause = new StringBuilder();

        /// <summary>
        /// HAVING Clause generated at execution
        /// </summary>
        [XmlIgnore]
        public StringBuilder execHavingClause = new StringBuilder();

        /// <summary>
        /// Custom Tag the can be used at execution time to store any object
        /// </summary>
        [XmlIgnore]
        public object Tag;

        /// <summary>
        /// Custom Tag the can be used at execution time to store any object
        /// </summary>
        [XmlIgnore]
        public object Tag2;

        /// <summary>
        /// Custom Tag the can be used at execution time to store any object
        /// </summary>
        [XmlIgnore]
        public object Tag3;

        /// <summary>
        /// Init all model references: Elements, Restrictions, etc.
        /// </summary>
        public void InitReferences()
        {
            if (Source.MetaData == null) return;

            foreach (var subModel in LINQSubModels)
            {
                subModel.MasterModel = this;
                subModel.Report = Report;
                subModel.InitReferences();
            }

            foreach (var subTable in LINQSubTables)
            {
                subTable.Model = this;
                subTable.Source = Source;
                subTable.InitParameters();
            }

            foreach (var element in Elements)
            {
                element.SetSourceReference(Source);
                element.Report = Report;
                element.Model = this;
            }

            foreach (var restriction in Restrictions)
            {
                restriction.SetSourceReference(Source);
                restriction.Report = Report;
                restriction.Model = this;
            }

            foreach (var restriction in AggregateRestrictions)
            {
                restriction.SetSourceReference(Source);
                restriction.Report = Report;
                restriction.Model = this;
            }

            if (Table != null)
            {
                Table.Source = Source;
                foreach (var column in Table.Columns)
                {
                    column.Source = Source;
                    column.MetaTable = Table;
                }
            }

            //clean up lost elements...
            ClearLostElements();

            InitCommonRestrictions();
        }

        /// <summary>
        /// Replaces the references [GUID] of a restriction expression by the SQL or the LINQ of the restrictions, in one pass: a value containing the reference of another restriction stays a plain text
        /// </summary>
        string replaceRestrictions(string expression, IEnumerable<ReportRestriction> restrictions)
        {
            var references = new Dictionary<string, ReportRestriction>();
            foreach (var restriction in restrictions.Where(i => !string.IsNullOrEmpty(i.GUID))) references.TryAdd("[" + restriction.GUID + "]", restriction);
            if (references.Count == 0) return expression;
            return System.Text.RegularExpressions.Regex.Replace(expression, string.Join("|", references.Keys.Select(System.Text.RegularExpressions.Regex.Escape)), m => IsLINQ ? references[m.Value].LINQText : references[m.Value].SQLText);
        }

        /// <summary>
        /// Parse and replace Common Restrictions in SQL by their values
        /// </summary>
        public string ParseCommonRestrictions(string sql)
        {
            if (string.IsNullOrEmpty(sql)) return "";

            foreach (var restr in ExecutionCommonRestrictions)
            {
                sql = sql.Replace(Repository.CommonRestrictionKeyword + restr.Name + "}", restr.SQLText);
                sql = sql.Replace(Repository.CommonValueKeyword + restr.Name + "}", restr.SQLText);
            }
            return ClearCommonRestrictions(sql);
        }

        /// <summary>
        /// Clear Common Restrictions from a SQL
        /// </summary>
        public static string ClearCommonRestrictions(string sql)
        {
            if (string.IsNullOrEmpty(sql)) return "";

            var result = Helper.ClearSQLKeywords(sql, Repository.CommonRestrictionKeyword, "1=1");
            return Helper.ClearSQLKeywords(result, Repository.CommonValueKeyword, "NULL");
        }


        /// <summary>
        /// Init all Common Restrictions of the model and build the CommonRestrictions property
        /// </summary>
        public void InitCommonRestrictions()
        {
            //Get common restrictions
            try
            {
                var sqlToParse = new StringBuilder("\r\n");
                if (!string.IsNullOrEmpty(Restriction)) sqlToParse.AppendLine(Restriction);
                if (!string.IsNullOrEmpty(AggregateRestriction)) sqlToParse.AppendLine(AggregateRestriction);
                if (!string.IsNullOrEmpty(SqlSelect)) sqlToParse.AppendLine(SqlSelect);
                if (!string.IsNullOrEmpty(SqlFrom)) sqlToParse.AppendLine(SqlFrom);
                if (!string.IsNullOrEmpty(SqlGroupBy)) sqlToParse.AppendLine(SqlGroupBy);
                if (!string.IsNullOrEmpty(SqlOrderBy)) sqlToParse.AppendLine(SqlOrderBy);
                if (!string.IsNullOrEmpty(SqlCTE)) sqlToParse.AppendLine(SqlCTE);

                if (!string.IsNullOrEmpty(Source.PreSQL)) sqlToParse.AppendLine(Source.PreSQL);
                if (!string.IsNullOrEmpty(Source.PostSQL)) sqlToParse.AppendLine(Source.PostSQL);
                if (!string.IsNullOrEmpty(PreSQL)) sqlToParse.AppendLine(PreSQL);
                if (!string.IsNullOrEmpty(PostSQL)) sqlToParse.AppendLine(PostSQL);

                //Keywords in tables
                var fromTables = new List<MetaTable>();
                foreach (ReportElement element in Elements)
                {
                    MetaTable table = element.MetaColumn.MetaTable;
                    if (table != null && !fromTables.Contains(table)) fromTables.Add(table);
                    //Add column SQL
                    sqlToParse.AppendLine(element.SQLColumn);
                }
                foreach (ReportRestriction restriction in Restrictions.Union(AggregateRestrictions))
                {
                    MetaTable table = restriction.MetaColumn.MetaTable;
                    if (table != null && !fromTables.Contains(table)) fromTables.Add(table);
                    //Add column SQL
                    sqlToParse.AppendLine(restriction.SQLColumn);
                }

                if (IsSQLModel) fromTables.Add(Table);

                foreach (var table in fromTables)
                {
                    if (!string.IsNullOrEmpty(table.Name)) sqlToParse.AppendLine(table.Name);
                    if (!string.IsNullOrEmpty(table.PreSQL)) sqlToParse.AppendLine(table.PreSQL);
                    if (!string.IsNullOrEmpty(table.PostSQL)) sqlToParse.AppendLine(table.PostSQL);
                    if (!string.IsNullOrEmpty(table.Sql)) sqlToParse.AppendLine(table.Sql);
                    if (!string.IsNullOrEmpty(table.WhereSQL)) sqlToParse.AppendLine(table.WhereSQL);
                }

                //Keywords in the SQL added to the joins for the model
                foreach (var joinOverride in JoinOverrides.Where(i => !i.Exclude && !string.IsNullOrWhiteSpace(i.AdditionalClause)))
                {
                    sqlToParse.AppendLine(joinOverride.AdditionalClause);
                }

                var finalSql = sqlToParse.ToString();
                var names = Helper.GetSQLKeywordNames(finalSql, Repository.CommonRestrictionKeyword);
                var valueNames = Helper.GetSQLKeywordNames(finalSql, Repository.CommonValueKeyword);
                names.AddRange(valueNames);

                foreach (var restrictionName in names)
                {
                    var commonRestriction = CommonRestrictions.FirstOrDefault(i => i.Name == restrictionName);
                    bool isCommonValue = valueNames.Contains(restrictionName);

                    if (commonRestriction == null)
                    {
                        commonRestriction = ReportRestriction.CreateReportRestriction();
                        commonRestriction.Name = restrictionName;
                        commonRestriction.DisplayName = restrictionName;
                        commonRestriction.TypeRe = ColumnType.Text;
                        CommonRestrictions.Add(commonRestriction);

                        if (isCommonValue)
                        {
                            //Common Value: Init Operator and type
                            commonRestriction.TypeRe = ColumnType.Numeric;
                            commonRestriction.Operator = Operator.ValueOnly;
                        }
                    }
                    commonRestriction.IsCommonValue = isCommonValue;
                }

                //clean restrictions not used
                CommonRestrictions.RemoveAll(i =>
                !finalSql.Contains(Repository.CommonRestrictionKeyword + i.Name + "}") &&
                !finalSql.Contains(Repository.CommonValueKeyword + i.Name + "}"));

                //Set references
                foreach (var restriction in CommonRestrictions)
                {
                    restriction.SetSourceReference(Source);
                    restriction.Report = Report;
                    restriction.Model = this;
                }
            }
            catch (Exception ex)
            {
                Helper.WriteLogException("InitCommonRestrictions", ex);
            }
        }

        /// <summary>
        /// Replaces the reference [GUID] of a lost restriction by a warning: the expression is inserted in the SQL or the LINQ script, so only the letters, digits and spaces of the name are kept
        /// </summary>
        static string replaceLostRestriction(string expression, ReportRestriction restriction)
        {
            if (string.IsNullOrEmpty(expression) || string.IsNullOrEmpty(restriction.GUID)) return expression;
            var name = System.Text.RegularExpressions.Regex.Replace(restriction.Name ?? "", @"[^\w .]", " ").Trim();
            return expression.Replace("[" + restriction.GUID + "]", "[(Warning) Restriction lost: " + name + "]");
        }

        /// <summary>
        /// Delete elements and restrictions with no source reference
        /// </summary>
        public void ClearLostElements()
        {
            if (Source.MetaData == null) return;

            int i = Elements.Count;
            while (--i >= 0)
            {
                if (Elements[i].MetaColumn == null) Elements.RemoveAt(i);
            }
            i = Restrictions.Count;
            while (--i >= 0)
            {
                if (string.IsNullOrWhiteSpace(Restriction)) Restrictions.RemoveAt(i);
                else if (Restrictions[i].MetaColumn == null)
                {
                    Restriction = replaceLostRestriction(Restriction, Restrictions[i]);
                    Restrictions.RemoveAt(i);
                }
                else if (!Restriction.Contains(Restrictions[i].GUID)) Restrictions.RemoveAt(i);
            }
            i = AggregateRestrictions.Count;
            while (--i >= 0)
            {
                if (string.IsNullOrWhiteSpace(AggregateRestriction)) AggregateRestrictions.RemoveAt(i);
                else if (AggregateRestrictions[i].MetaColumn == null)
                {
                    AggregateRestriction = replaceLostRestriction(AggregateRestriction, AggregateRestrictions[i]);
                    AggregateRestrictions.RemoveAt(i);
                }
                else if (!AggregateRestriction.Contains(AggregateRestrictions[i].GUID)) AggregateRestrictions.RemoveAt(i);
            }
        }

        /// <summary>
        /// Set column names for the elements before building the SQL
        /// </summary>
        public void SetColumnsName()
        {
            int colIndex = 0;
            foreach (ReportElement element in Elements) element.SQLColumnName = UseRawSQL ? element.MetaColumn.Name : string.Format("C{0}", colIndex++);
        }

        /// <summary>
        /// Add Sub-Reports elements to the SQL
        /// </summary>
        void AddSubReportsElements()
        {
            //Add elements for sub-reports
            foreach (var el in Elements.Where(i => i.MetaColumn.SubReports.Count > 0 && i.PivotPosition != PivotPosition.Data).ToList())
            {
                foreach (var subreport in el.MetaColumn.SubReports)
                {
                    foreach (var guid in subreport.Restrictions)
                    {
                        addHiddenElement(guid);
                    }
                }
            }
        }

        void addHiddenElement(string MetaColumnGUID)
        {
            if (!Elements.Exists(i => i.MetaColumnGUID == MetaColumnGUID))
            {
                //Add the element
                ReportElement element = ReportElement.Create();
                element.Source = Source;
                element.Report = Report;
                element.Model = this;
                element.MetaColumnGUID = MetaColumnGUID;
                element.PivotPosition = PivotPosition.Hidden;
                element.IsForNavigation = true;
                element.SortOrder = ReportElement.kNoSortKeyword;
                Elements.Add(element);
            }
        }

        /// <summary>
        /// Description of the joins chosen to build the SQL
        /// </summary>
        [XmlIgnore]
        public StringBuilder JoinLogs = null;

        void filterLINQFromTables()
        {
            //For LINQ, keep only SQL tables having joins defined...
            if (IsLINQ)
            {
                foreach (var table in FromTables.Where(i => i.IsSQL && !Source.MetaData.Joins.Exists(j => j.LeftTableGUID == i.GUID || j.RightTableGUID == i.GUID)).ToList())
                {
                    //but we need at least one table per source
                    if (FromTables.Exists(i => i != table && i.Source.GUID == table.Source.GUID)) FromTables.Remove(table);
                }
            }
        }

        /// <summary>
        /// Initializes the model its reference model
        /// </summary>
        public void InitFromReferenceModel()
        {
            var refModel = ReferenceModel;
            if (refModel != null)
            {
                //First add elements to add at the end
                foreach (var element in refModel.Elements.Where(i => i.InsertPosition == 0))
                {
                    if (!Elements.Exists(i => element.PivotPosition == i.PivotPosition && element.MetaColumnGUID == i.MetaColumnGUID))
                    {
                        Elements.Add(element);
                    }
                }

                //Then elements with specified positive position
                foreach (var element in refModel.Elements.Where(i => i.InsertPosition > 0))
                {
                    if (!Elements.Exists(i => element.PivotPosition == i.PivotPosition && element.MetaColumnGUID == i.MetaColumnGUID))
                    {
                        //use insert position
                        var pos = element.InsertPosition - 1;
                        pos = Math.Max(pos, 0);
                        if (pos >= Elements.Count) Elements.Add(element);
                        else Elements.Insert(pos, element);
                    }
                }

                //Then elements with specified negative position
                foreach (var element in refModel.Elements.Where(i => i.InsertPosition < 0))
                {
                    if (!Elements.Exists(i => element.PivotPosition == i.PivotPosition && element.MetaColumnGUID == i.MetaColumnGUID))
                    {
                        //use insert position
                        var pos = Elements.Count + element.InsertPosition - 2;
                        pos = Math.Max(pos, 0);
                        if (pos >= Elements.Count) Elements.Add(element);
                        else Elements.Insert(pos, element);
                    }
                }

                InitRestrictionsFromReferenceModel(refModel);

                InitReferences();
            }
        }

        /// <summary>
        /// Initializes the model restrictions from a reference model
        /// </summary>
        public void InitRestrictionsFromReferenceModel(ReportModel refModel)
        {
            if (HasStandardRestrictions)
            {
                foreach (var restriction in refModel.Restrictions)
                {
                    if (!Restrictions.Exists(i => restriction.MetaColumnGUID == i.MetaColumnGUID))
                    {
                        Restrictions.Add(restriction);
                        if (!string.IsNullOrEmpty(Restriction)) Restriction = Restriction.TrimEnd() + "\r\n" + (IsLINQ ? "&&" : "AND") + " ";
                        Restriction += restriction.Pattern;
                    }
                }
            }

            if (HasStandardAggregateRestrictions)
            {
                foreach (var restriction in refModel.AggregateRestrictions)
                {
                    if (!AggregateRestrictions.Exists(i => restriction.MetaColumnGUID == i.MetaColumnGUID))
                    {
                        AggregateRestrictions.Add(restriction);
                        if (!string.IsNullOrEmpty(AggregateRestriction)) AggregateRestriction = AggregateRestriction.TrimEnd() + "\r\n" + (IsLINQ ? "&&" : "AND") + " ";
                        AggregateRestriction += restriction.Pattern;
                    }
                }
            }
        }


        /// <summary>
        /// Build the SQL for the model
        /// </summary>
        public void BuildQuery(bool forConversion = false, bool forceRestrictionsTables = false)
        {
            try
            {
                ExecutionError = "";
                Sql = "";

                if (IsSQLModel && UseRawSQL)
                {
                    Sql = Table.Sql;
                    Sql = ParseCommonRestrictions(Sql);
                    return;
                }

                if (Source.MetaData == null) return;

                if (!forConversion) AddSubReportsElements();

                InitReferences();

                execSelectClause = new StringBuilder();
                execCTEClause = "";
                execFromClause = new StringBuilder();
                execWhereClause = new StringBuilder(Restriction.Trim());
                var execGroupByLINQ = new StringBuilder();
                execGroupByClause = new StringBuilder();
                execOrderByNameClause = new StringBuilder();
                execHavingClause = new StringBuilder(AggregateRestriction.Trim());
                execOrderByClause = new StringBuilder();

                //build restriction
                RestrictionText = "";
                execWhereClause = new StringBuilder(replaceRestrictions(execWhereClause.ToString(), ExecutionRestrictions));
                if (Report.CheckingExecution && !IsLINQ)
                {
                    if (execWhereClause.ToString().Trim().Length == 0) execWhereClause.Append("1=0");
                    else execWhereClause.Append(" AND (1=0)");
                }

                execHavingClause = new StringBuilder(replaceRestrictions(execHavingClause.ToString(), ExecutionAggregateRestrictions));

                foreach (ReportRestriction restriction in ExecutionRestrictions.Union(ExecutionAggregateRestrictions).Union(ExecutionCommonRestrictions).OrderBy(i => i.DisplayOrderRE))
                {
                    if (restriction.HasValue || restriction.BlankValues != RestrictionBlanksOptions.Default) Helper.AddValue(ref RestrictionText, "\r\n", restriction.DisplayText);
                }

                bool noGroupBy = GetElements(PivotPosition.Data).Count() == 0 && Elements.Count(i => i.IsAggregateEl) == 0 && execHavingClause.Length == 0;

                //build select
                FromTables = new List<MetaTable>();
                if (Elements.Count > 0)
                {
                    List<string> selectColumns = new List<string>();
                    List<string> groupByColumns = new List<string>();
                    if (!forConversion) SetColumnsName();
                    foreach (ReportElement element in Elements)
                    {
                        string sqlColumn = string.Format("{0} AS {1}", element.SQLColumn, element.SQLColumnName);
                        if (IsLINQ)
                        {
                            sqlColumn = !noGroupBy && element.IsNotAggregate ? string.Format("{0}=g.Key.{0}", element.SQLColumnName) : string.Format("{0}={1}", element.SQLColumnName, element.LINQColumnName);
                        }

                        if (!selectColumns.Contains(sqlColumn))
                        {
                            Helper.AddValue(ref execSelectClause, ",\r\n", "  " + sqlColumn);
                            selectColumns.Add(sqlColumn);
                        }

                        MetaTable table = element.MetaColumn.MetaTable;
                        if (table != null && !FromTables.Contains(table)) FromTables.Add(table);

                        if (!noGroupBy && element.IsNotAggregate)
                        {
                            if (groupByColumns.Contains(element.SQLColumn) && !IsLINQ) continue;

                            if (IsLINQ) Helper.AddValue(ref execGroupByClause, ",\r\n", string.Format("  {0}={1}", element.SQLColumnName, element.LINQColumnName));
                            else Helper.AddValue(ref execGroupByClause, ", ", element.SQLColumn);

                            groupByColumns.Add(element.SQLColumn);
                        }
                    }

                    foreach (ReportRestriction restriction in ExecutionRestrictions.Union(ExecutionAggregateRestrictions))
                    {
                        MetaTable table = restriction.MetaColumn.MetaTable;
                        if (table != null && !FromTables.Contains(table) && (restriction.HasValue || restriction.BlankValues != RestrictionBlanksOptions.Default || forceRestrictionsTables) && restriction.Operator != Operator.ValueOnly) FromTables.Add(table);
                    }

                    //Clear group by clause if not necessary
                    if (noGroupBy) execGroupByClause = new StringBuilder();

                    List<string> orderColumns = new List<string>();
                    UpdateFinalSortOrders();
                    buildOrderClause(GetElements(PivotPosition.Page), orderColumns, ref execOrderByClause, ref execOrderByNameClause, noGroupBy);
                    buildOrderClause(GetElements(PivotPosition.Row), orderColumns, ref execOrderByClause, ref execOrderByNameClause, noGroupBy);
                    buildOrderClause(GetElements(PivotPosition.Column), orderColumns, ref execOrderByClause, ref execOrderByNameClause, noGroupBy);
                    buildOrderClause(GetElements(PivotPosition.Data), orderColumns, ref execOrderByClause, ref execOrderByNameClause, noGroupBy);

                    bool joinsOK = buildFromClause();
                    if (IsLINQ)
                    {
                        //For LINQ, keep only SQL tables having joins defined...
                        filterLINQFromTables();
                        //and build group by tables
                        foreach (var table in FromTables) Helper.AddValue(ref execGroupByLINQ, ",", table.LINQResultName);
                    }

                    if (!joinsOK && IsLINQ)
                    {
                        //Try to add SQL tables joins from the same source...
                        AdditionalFromTables = new List<MetaTable>();
                        foreach (var join in GetModelJoins())
                        {
                            if (!FromTables.Contains(join.LeftTable) && join.LeftTable.IsSQL && FromTables.Exists(i => i.LINQSourceGUID == join.LeftTable.LINQSourceGUID))
                            {
                                AdditionalFromTables.Add(join.LeftTable);
                            }
                            if (!FromTables.Contains(join.RightTable) && join.RightTable.IsSQL && FromTables.Exists(i => i.LINQSourceGUID == join.RightTable.LINQSourceGUID))
                            {
                                AdditionalFromTables.Add(join.RightTable);
                            }
                        }

                        //Try to join again...
                        if (AdditionalFromTables.Count > 0)
                        {
                            joinsOK = buildFromClause();
                        }
                    }
                    if (!joinsOK)
                    {
                        var errMessage = "Unable to link all elements using the joins defined...\r\nAdd Joins to your Data Source\r\nOR remove elements or restrictions in your model\r\nOR add relevant elements or restrictions in your model.";
                        if (JoinLogs != null) JoinLogs.AppendLine("\r\n" + errMessage);
                        throw new Exception(errMessage);
                    }

                    if (!IsLINQ)
                    {
                        //Get CTE first
                        var topClause = (Connection.ConnectionType == ConnectionType.MSSQLServer && MaxNumberOfRecords > 0) ? $" TOP {MaxNumberOfRecords}" : "";
                        var distinctClause = (UseSelectDistinct && execGroupByClause.Length == 0) ? " DISTINCT" : "";
                        execSelect = $"SELECT{distinctClause}{topClause}\r\n";
                        execSelect = !string.IsNullOrEmpty(SqlSelect) ? withLineFeed(SqlSelect) : execSelect;
                        Sql = !string.IsNullOrEmpty(SqlCTE) ? withLineFeed(SqlCTE) : execCTEClause;
                        Sql += execSelect;
                        Sql += string.Format("{0}\r\n", execSelectClause);
                        Sql += !string.IsNullOrEmpty(SqlFrom) ? withLineFeed(SqlFrom) : string.Format("FROM {0}", execFromClause);

                        var whereClause = execWhereClause.ToString();
                        //Limit Max number of records for Oracle
                        if (Connection.ConnectionType == ConnectionType.Oracle && MaxNumberOfRecords > 0)
                        {
                            whereClause = $"rownum <= {MaxNumberOfRecords}";
                            if (execWhereClause.Length > 0) whereClause += $" AND ({execWhereClause})";
                        }

                        if (whereClause.Length > 0) Sql += string.Format("WHERE {0}\r\n", whereClause);

                        if (execGroupByClause.Length > 0 || !string.IsNullOrEmpty(SqlGroupBy)) Sql += (!string.IsNullOrEmpty(SqlGroupBy) ? SqlGroupBy : string.Format("GROUP BY {0}", execGroupByClause)) + "\r\n";
                        if (execHavingClause.Length > 0) Sql += string.Format("HAVING {0}\r\n", execHavingClause);
                        if (!forConversion && (execOrderByClause.Length > 0 || !string.IsNullOrEmpty(SqlOrderBy))) Sql += (!string.IsNullOrEmpty(SqlOrderBy) ? SqlOrderBy : string.Format("ORDER BY {0}", execOrderByClause)) + "\r\n";

                        //Limit Max number of records for MySQL
                        if ((Connection.ConnectionType == ConnectionType.MySQL || Connection.ConnectionType == ConnectionType.PostgreSQL) && MaxNumberOfRecords > 0) Sql += $"LIMIT {MaxNumberOfRecords}\r\n";

                        //Finally inject common restriction values
                        if (!forConversion) Sql = ParseCommonRestrictions(Sql);
                    }
                    else
                    {
                        initSubModelsAndTables();

                        LINQSelect = !string.IsNullOrEmpty(SqlFrom) ? SqlFrom : string.Format("from {0}", execFromClause);
                        if (execWhereClause.Length > 0) LINQSelect += string.Format("\r\nwhere\r\n{0}\r\n", execWhereClause);

                        if (!noGroupBy)
                        {
                            LINQSelect += string.Format("\r\ngroup new {{ {0} }} by ", execGroupByLINQ);
                            if (execGroupByClause.Length == 0) LINQSelect += "1"; //Case no dimension for aggregate
                            else if (execGroupByClause.Length > 0) LINQSelect += string.Format("new {{\r\n{0}\r\n}}", execGroupByClause); //With dimensions
                            LINQSelect += " into g\r\n";
                        }

                        if (execHavingClause.Length > 0) LINQSelect += string.Format("\r\nwhere\r\n{0}\r\n", execHavingClause);
                        if (execOrderByClause.Length > 0) LINQSelect += string.Format("\r\norderby {0}\r\n", execOrderByClause);
                        LINQSelect += string.Format("\r\nselect new {{\r\n{0}\r\n}}", execSelectClause);
                    }
                }
                else
                {
                    if (IsLINQ) initSubModelsAndTables();
                }
            }
            catch (TemplateCompilationException ex)
            {
                LINQSelect = "";
                Sql = "";
                ExecutionError = string.Format("Error when building the query:\r\n{0}", Helper.GetExceptionMessage(ex));
            }
            catch (Exception ex)
            {
                LINQSelect = "";
                Sql = "";
                ExecutionError = string.Format("Error when building the query:\r\n{0}", ex.Message);
            }
        }


        //Ensure a clause overriding the generated SQL ends with a line feed, so the next SQL keyword is not glued to it
        static string withLineFeed(string clause)
        {
            return clause.EndsWith("\n") ? clause : clause + "\r\n";
        }

        bool buildFromClause()
        {
            //Handle additional from tables for LINQ joins
            if (AdditionalFromTables.Count > 0)
            {
                foreach (var newTable in AdditionalFromTables)
                {
                    if (!FromTables.Contains(newTable)) FromTables.Add(newTable);
                }
                filterLINQFromTables();
                AdditionalFromTables.Clear();
            }

            //For LINQ, remove duplicate tables given the same Data Source                    
            if (IsLINQ)
            {
                var tables = new List<MetaTable>();
                foreach (var table in FromTables)
                {
                    if (!tables.Exists(i => i.LINQResultName == table.LINQResultName)) tables.Add(table);
                }
                FromTables = tables;
            }

            List<MetaTable> extraWhereTables = FromTables.Where(i => !string.IsNullOrEmpty(i.WhereSQL)).ToList();
            ExecTableJoins = new List<MetaJoin>();
            if (FromTables.Count == 1)
            {
                if (!IsLINQ)
                {
                    string CTE = "", name = "";
                    FromTables[0].GetExecSQLName(ref CTE, ref name);
                    execCTEClause = Helper.AddCTE(execCTEClause, CTE);
                    execFromClause.Append(name + "\r\n");
                }
                else
                {
                    execFromClause.Append(FromTables[0].LINQExpressionName + "\r\n");
                }
                if (JoinLogs != null) JoinLogs.AppendLine("Only one table: No join required.");
            }
            else
            {
                //multiple tables: get the tree of joins having the minimal weight
                if (JoinLogs != null)
                {
                    if (JoinsToUse.Count > 0) JoinLogs.AppendFormat("Joins of the Data Source used by the model: {0}\r\n", JoinsToUse.Count);
                    foreach (var joinOverride in JoinOverrides.Where(i => !i.IsEmpty))
                    {
                        var join = Source.MetaData.Joins.FirstOrDefault(i => i.GUID == joinOverride.JoinGUID);
                        if (join != null) JoinLogs.AppendFormat("Join '{0}' changed for the model: {1}\r\n", join.Name, joinOverride.GetDescription());
                    }
                }
                var joinTree = JoinResolver.Resolve(GetModelJoins(), FromTables, IsLINQ, JoinLogs);
                if (joinTree == null)
                {
                    //No link...
                    return false;
                }

                ExecTableJoins = joinTree.Joins;

                //Extra restriction of the intermediate tables
                foreach (var table in ExecTableJoins.Select(i => i.LeftTable).Union(ExecTableJoins.Select(i => i.RightTable)))
                {
                    if (!string.IsNullOrWhiteSpace(table.WhereSQL) && !extraWhereTables.Contains(table)) extraWhereTables.Add(table);
                }

                if (!IsLINQ)
                {
                    execFromClause = new StringBuilder(getSQLJoins(joinTree.Root, extraWhereTables) + "\r\n");
                }
                else
                {
                    execFromClause = new StringBuilder(joinTree.Root.LINQExpressionName + "\r\n");
                    foreach (var join in ExecTableJoins)
                    {
                        execFromClause.AppendFormat("join {0} on\r\n{1}\r\n", join.RightTable.LINQExpressionName, getJoinClause(join, extraWhereTables));
                    }
                    execFromClause.Append("\r\n");
                }

                if (JoinLogs != null)
                {
                    JoinLogs.Append("\r\n" + (IsLINQ ? "LINQ" : "SQL") + " Generated:\r\n");
                    JoinLogs.Append(execFromClause.ToString());
                }
            }

            //add extra where clause
            if (!IsLINQ)
            {
                foreach (var table in extraWhereTables)
                {
                    if (!string.IsNullOrWhiteSpace(table.WhereSQL))
                    {
                        string where = RazorHelper.CompileExecute(table.WhereSQL, table);
                        if (!string.IsNullOrWhiteSpace(where))
                        {
                            if (execWhereClause.Length != 0) execWhereClause.Append("\r\nAND ");
                            execWhereClause.AppendFormat("({0})", where);
                        }
                    }
                }
            }

            return true;
        }

        //Join clause, for an outer join the extra restriction of the table is added in the ON clause
        string getJoinClause(MetaJoin join, List<MetaTable> extraWhereTables)
        {
            string result = join.Clause.Trim();
            MetaTable extraWhereTable = null;
            if (join.JoinType == JoinType.LeftOuter && !string.IsNullOrEmpty(join.RightTable.WhereSQL)) extraWhereTable = join.RightTable;
            else if (join.JoinType == JoinType.RightOuter && !string.IsNullOrWhiteSpace(join.LeftTable.WhereSQL)) extraWhereTable = join.LeftTable;

            if (extraWhereTable != null)
            {
                string where = RazorHelper.CompileExecute(extraWhereTable.WhereSQL, extraWhereTable);
                if (!string.IsNullOrEmpty(where)) result += " AND " + where;
                extraWhereTables.Remove(extraWhereTable);
            }
            return result;
        }

        //Nested SQL joins of a table of the joins tree: the joins of a child table are always nested in parentheses
        string getSQLJoins(MetaTable table, List<MetaTable> extraWhereTables)
        {
            string CTE = "", result = "";
            table.GetExecSQLName(ref CTE, ref result);
            execCTEClause = Helper.AddCTE(execCTEClause, CTE);

            foreach (var join in ExecTableJoins.Where(i => i.LeftTableGUID == table.GUID))
            {
                var childSQL = getSQLJoins(join.RightTable, extraWhereTables);
                if (join.JoinType != JoinType.Cross) result = $"({result}\r\n{join.SQLJoinType} {childSQL}\r\n    ON {getJoinClause(join, extraWhereTables)})";
                else result = $"({result}\r\n{join.SQLJoinType} {childSQL})";
            }
            return result;
        }

        /// <summary>
        /// Update the final sort orders
        /// </summary>
        public void UpdateFinalSortOrders()
        {
            updateFinalSortOrder(GetElements(PivotPosition.Page));
            updateFinalSortOrder(GetElements(PivotPosition.Row));
            updateFinalSortOrder(GetElements(PivotPosition.Column));
            updateFinalSortOrder(GetElements(PivotPosition.Data));
        }

        void updateFinalSortOrder(IEnumerable<ReportElement> elements)
        {
            for (int i = 0; i < elements.Count(); i++)
            {
                ReportElement element = elements.ElementAt(i);
                if (element.SortOrder != ReportElement.kNoSortKeyword)
                {
                    if (element.SortOrder == ReportElement.kAutomaticAscSortKeyword) element.FinalSortOrder = string.Format("{0:000} {1}", 100 + i, ReportElement.kAscendantSortKeyword);
                    else if (element.SortOrder == ReportElement.kAutomaticDescSortKeyword) element.FinalSortOrder = string.Format("{0:000} {1}", 100 + i, ReportElement.kDescendantSortKeyword);
                    else element.FinalSortOrder = element.SortOrder;
                }
            }
        }

        bool hasGroupBy
        {
            get { return execGroupByClause.Length > 0; }
        }

        void buildOrderClause(IEnumerable<ReportElement> elements, List<string> orderColumns, ref StringBuilder orderClause, ref StringBuilder orderClauseName, bool noGroupBy)
        {
            //numeric order: "2 Ascendant" comes before the automatic sorts "100 Ascendant", "101 Ascendant"...
            foreach (ReportElement element in elements.OrderBy(i => i.FinalSort))
            {
                if (!orderColumns.Contains(element.SQLColumn) && element.IsSorted)
                {
                    string SQLascdesc = element.SortOrder.Contains(ReportElement.kAscendantSortKeyword) ? " ASC" : " DESC";
                    string LINQascdesc = element.SortOrder.Contains(ReportElement.kAscendantSortKeyword) ? "" : " descending";
                    var colName = element.SQLColumn + SQLascdesc;
                    if (IsLINQ)
                    {
                        colName = string.Format("{0}{1}", (!noGroupBy && element.IsNotAggregate ? "g.Key." + element.SQLColumnName : element.LINQColumnName), LINQascdesc);
                    }

                    Helper.AddValue(ref orderClause, ",", colName);
                    Helper.AddValue(ref orderClauseName, ",", element.SQLColumnName + SQLascdesc);
                    orderColumns.Add(element.SQLColumn);
                }
            }
        }

        DbCommand _command;
        /// <summary>
        /// Cancel the model execution
        /// </summary>
        public void CancelCommand()
        {
            if (_command != null)
            {
                _command.Cancel();
            }
        }

        void executePrePostStatement(string sql, string prefix, string name, bool ignoreErrors, object model)
        {
            if (!string.IsNullOrEmpty(sql))
            {
                try
                {
                    Report.LogMessage("Model '{0}': Executing {1}-SQL statement for '{2}'...", Name, prefix, name);
                    string finalSql = RazorHelper.CompileExecute(sql, model);
                    if (!string.IsNullOrEmpty(finalSql))
                    {
                        _command.CommandText = ParseCommonRestrictions(finalSql);
                        _command.ExecuteNonQuery();
                    }
                    else Report.LogMessage("No SQL to execute...");
                }
                catch (Exception ex)
                {
                    string error = string.Format("Model '{0}': Error got during execution of {1}-SQL statement for '{2}'\r\n{3}", Name, prefix, name, ex.Message);
                    if (ignoreErrors) Report.LogMessage(error);
                    else throw new Exception(error);
                }
            }
        }
        void executePrePostStatements(bool isPre)
        {
            if (FromTables == null) return;

            foreach (var table in FromTables)
            {
                executePrePostStatement(isPre ? table.PreSQL : table.PostSQL, isPre ? "Pre" : "Post", table.Name, table.IgnorePrePostError, table);
            }
        }

        /// <summary>
        /// Execute custom Razor script for the model: Pre Load, Post Load and Final
        /// </summary>
        public void ExecuteLoadScript(string script, string name, object model)
        {
            if (!string.IsNullOrEmpty(script))
            {
                try
                {
                    RazorHelper.CompileExecute(script, model);
                }
                catch (Exception razorException)
                {
                    throw new Exception(string.Format("Error when executing '{0}'.\r\n{1}", name, razorException.Message));
                }
            }
        }

        void checkRunningModels(string key, Dictionary<string, ReportModel> runningModels)
        {
            var share = _preparedShare ?? (ShareResultTable && !Elements.Exists(i => i.IsEnum && i.ShowAllEnums));
            if (share) //Do not share if show all enums as we will add rows to the result table
            {
                lock (runningModels)
                {
                    if (runningModels.ContainsKey(key))
                    {
                        //check if we can reuse the current running query: same source, same connection string and same pre/Post SQL
                        ReportModel runningModel = runningModels[key];
                        if (Source == runningModel.Source
                            && IsSubModel == runningModel.IsSubModel
                            && Connection.ConnectionType == runningModel.Connection.ConnectionType
                            && Connection.FullConnectionString == runningModel.Connection.FullConnectionString
                            && string.IsNullOrEmpty(runningModel.ExecutionError)
                            && ((PreSQL == null && runningModel.PreSQL == null) || (PreSQL.Trim() == runningModel.PreSQL.Trim()))
                            && ((PostSQL == null && runningModel.PostSQL == null) || (PostSQL.Trim() == runningModel.PostSQL.Trim()))
                            && ((PreLoadScript == null && runningModel.PreLoadScript == null) || (PreLoadScript.Trim() == runningModel.PreLoadScript.Trim()))
                            && ((LoadScript == null && runningModel.LoadScript == null) || (LoadScript.Trim() == runningModel.LoadScript.Trim()))
                            )
                        {
                            //we can wait to get the same data table 
                            var runningName = runningModel.MasterModel != null ? runningModel.MasterModel.Name + " > " + runningModel.Name : runningModel.Name;
                            if (!IsSubModel) Report.LogMessage("Model '{0}': Getting result table from model '{1}'...", Name, runningName);
                            else Report.LogMessage("Model '{0}': Getting result table of sub-model '{1}' from model '{2}'...", MasterModel.Name, Name, runningName);
                            while (!Report.Cancel && !runningModel._resultTableAvailable)
                            {
                                if (!string.IsNullOrEmpty(runningModel.ExecutionError)) break;
                                Thread.Sleep(100);
                            }

                            if (runningModel.ResultTable != null)
                            {
                                //Set the result table in the model
                                ResultTable = runningModel.ResultTable;
                                MaxRowsReached = runningModel.MaxRowsReached;
                                MaxRowsLimit = runningModel.MaxRowsLimit;
                                MaxRowsOfModel = runningModel.MaxRowsOfModel;
                            }
                        }
                    }
                    else
                    {
                        runningModels.Add(key, this);
                    }
                }
            }
        }

        void checkRunningSubTables(MetaTable subTable, Dictionary<string, MetaTable> runningSubTables)
        {
            if (ShareResultTable)
            {
                lock (runningSubTables)
                {
                    if (runningSubTables.ContainsKey(subTable.GUID))
                    {
                        //check if we can reuse the current running No SQL: same source, same connection string and same definition
                        MetaTable runningTable = runningSubTables[subTable.GUID];
                        if (subTable.Source == runningTable.Source
                            && subTable.Model.Connection.ConnectionType == runningTable.Model.Connection.ConnectionType
                            && subTable.Model.Connection.FullConnectionString == runningTable.Model.Connection.FullConnectionString
                            && string.IsNullOrEmpty(runningTable.Model.ExecutionError)
                            && subTable.IsIdentical(runningTable)
                            )
                        {
                            //we can wait to get the same data table 
                            Report.LogMessage("Model '{0}': Getting result table of No SQL table '{1}' from model '{2}'...", Name, subTable.Name, runningTable.Model.Name);
                            while (!Report.Cancel && runningTable.NoSQLTable == null)
                            {
                                if (!string.IsNullOrEmpty(runningTable.Model.ExecutionError)) break;
                                Thread.Sleep(100);
                            }

                            if (runningTable.NoSQLTable != null)
                            {
                                //Set the result table
                                subTable.NoSQLTable = runningTable.NoSQLTable;
                            }
                        }
                    }
                    else
                    {
                        runningSubTables.Add(subTable.GUID, subTable);
                    }
                }
            }
        }

        /// <summary>
        /// Current list of tables used for the join
        /// </summary>
        [XmlIgnore]
        public List<MetaJoin> ExecTableJoins = null;

        /// <summary>
        /// Current list of result tables for the model execution
        /// </summary>
        [XmlIgnore]
        public Dictionary<string, DataTable> ExecResultTables = null;

        void initMongoStagesScript(MetaTable modelTable, MetaTable subTable)
        {
            //Mongo stages handling
            var script = "";
            //Restrictions = match stage
            var restrs = Restrictions.Where(i => i.MetaColumn != null && i.MetaColumn.MetaTable.HasSameMongoCollection(subTable)).ToList();
            if (restrs.Count > 0)
            {
                var restrStr = "";
                foreach (var restr in restrs)
                {
                    //check that the column is defined in the current table
                    if (!modelTable.Columns.Exists(i => i.Name == restr.MetaColumn.Name)) continue;

                    restrStr += restr.MongoText;
                }

                if (!string.IsNullOrEmpty(restrStr))
                {
                    script += @$"
    //Restrictions
    metaTable.MongoStages.Add(
        new BsonDocument(
            ""$match"",
            new BsonDocument({Helper.QuoteCSharp(subTable.GetValue(MetaTable.ParameterNameMongoRestrictionOperator))},
                new BsonArray {{
{restrStr}                }}
    )));
";
                }
            }
            //Elements = Project stage
            var elementsToSelect = Elements.Where(i => i.MetaColumn != null && i.MetaColumn.MetaTable != null && i.MetaColumn.MetaTable.GUID == subTable.GUID).ToList();
            var colNames = new List<string>();
            if (elementsToSelect.Count > 0)
            {

                foreach (var colName in (from c in elementsToSelect select c.MetaColumn.Name).Distinct())
                {
                    colNames.Add(colName);
                }
            }
            //Add restriction elements used for LINQ
            foreach (var colName in (from c in restrs select c.MetaColumn.Name).Distinct())
            {
                colNames.Add(colName);
            }
            //elements used to perform the LINQ joins: we parse all columns defined in the sources involved
            foreach (var join in ExecTableJoins)
            {
                var sources = new List<MetaSource>();
                if (!sources.Contains(join.LeftTable.Source)) sources.Add(join.LeftTable.Source);
                if (!sources.Contains(join.RightTable.Source)) sources.Add(join.RightTable.Source);
                foreach (var s in sources)
                {
                    foreach (var t in s.MetaData.Tables)
                    {
                        foreach (var col in t.Columns)
                        {
                            if (join.Clause.Contains(string.Format("{0}[{1}]", col.MetaTable.LINQResultName, Helper.QuoteCSharp(col.Name))))
                            {
                                colNames.Add(col.Name);
                            }
                        }
                    }
                }
            }
            if (colNames.Count > 0)
            {
                var elementStr = "";
                foreach (var colName in colNames.Distinct())
                {
                    //check that the column is defined in the current table
                    if (!modelTable.Columns.Exists(i => i.Name == colName)) continue;

                    elementStr += $"{{{Helper.QuoteCSharp(colName)},1}},\r\n";
                }

                if (!string.IsNullOrEmpty(elementStr))
                {
                    script += @$"
    //Elements
    metaTable.MongoStages.Add(
        new BsonDocument(
            ""$project"",
            new BsonDocument {{
{elementStr}            }}
    ));
";
                }
            }

            if (!string.IsNullOrEmpty(script))
            {
                subTable.MongoStagesScript = @$"@using MongoDB.Bson
@{{
    //Script generated on {DateTime.Now.ToShortDateString()} at {DateTime.Now.ToLongTimeString()}
    MetaTable metaTable = Model;
{script}
}}";
            }
        }

        void initSubModelsAndTables()
        {
            //Build current sub-models
            if (LINQSubModels == null) LINQSubModels = new List<ReportModel>();

            var currentSubModels = LINQSubModels.ToList();
            LINQSubModels.Clear();

            var SQLtables = FromTables.Where(i => i.IsSQL).ToList();
            if (ExecTableJoins != null)
            {
                //Add other SQL tables involved in Joins...
                foreach (var join in ExecTableJoins)
                {
                    if (join.LeftTable.IsSQL && !SQLtables.Contains(join.LeftTable)) SQLtables.Add(join.LeftTable);
                }
            }

            foreach (var table in SQLtables)
            {
                //Only one sub-model per source
                if (LINQSubModels.Exists(i => i.SourceGUID == table.LINQSourceGUID)) continue;

                var subModel = currentSubModels.FirstOrDefault(i => i.SourceGUID == table.LINQSourceGUID);
                if (subModel == null)
                {
                    subModel = new ReportModel() { SourceGUID = table.LINQSourceGUID };
                }
                subModel.Name = table.Source.Name;
                subModel.MasterModel = this;
                subModel.Report = Report;
                subModel.InitReferences();
                LINQSubModels.Add(subModel);
            }

            //Add elements involved
            foreach (var subModel in LINQSubModels)
            {
                var source = subModel.Source;

                //Elements in the select
                var elementsToSelect = Elements.Where(i => i.MetaColumn != null && i.MetaColumn.MetaTable != null && i.MetaColumn.MetaTable.LINQSourceGUID == subModel.SourceGUID).ToList();
                var currentElements = subModel.Elements.ToList();
                subModel.Elements.Clear();
                foreach (var element in elementsToSelect)
                {
                    var element2 = currentElements.FirstOrDefault(i => i.MetaColumnGUID == element.MetaColumnGUID);
                    if (element2 == null)
                    {
                        //Create the element
                        element2 = ReportElement.Create();
                        element2.MetaColumnGUID = element.MetaColumnGUID;
                    }
                    subModel.Elements.Add(element2);
                    element2.Name = element.Name;
                    element2.PivotPosition = SubModelsSetAggr ? element.PivotPosition : PivotPosition.Row;
                    element2.AggregateFunction = element.AggregateFunction;
                }

                //elements used to perform the LINQ joins: we parse all columns defined in the sources involved
                foreach (var join in ExecTableJoins)
                {
                    var sources = new List<MetaSource>();
                    if (!sources.Contains(join.LeftTable.Source)) sources.Add(join.LeftTable.Source);
                    if (!sources.Contains(join.RightTable.Source)) sources.Add(join.RightTable.Source);
                    foreach (var s in sources)
                    {
                        foreach (var t in s.MetaData.Tables)
                        {
                            foreach (var col in t.Columns)
                            {
                                if (join.Clause.Contains(string.Format("{0}[{1}]", col.MetaTable.LINQResultName, Helper.QuoteCSharp(col.Name))))
                                {
                                    subModel.addHiddenElement(col.GUID);
                                }
                            }
                        }
                    }
                }

                //elements used to perform the LINQ restrictions
                foreach (var restr in Restrictions.Union(AggregateRestrictions).Where(i => i.MetaColumn != null && i.MetaColumn.MetaTable != null && i.MetaColumn.MetaTable.LINQSourceGUID == subModel.SourceGUID))
                {
                    subModel.addHiddenElement(restr.MetaColumnGUID);
                }

                if (SubModelsSetRestr)
                {
                    foreach (var restr in Restrictions.Where(i => i.MetaColumn != null && i.MetaColumn.MetaTable != null && i.MetaColumn.MetaTable.LINQSourceGUID == subModel.SourceGUID))
                    {
                        //propagate restrictions
                        var restriction = subModel.Restrictions.FirstOrDefault(i => i.MetaColumnGUID == restr.MetaColumnGUID);
                        if (restriction == null)
                        {
                            restriction = ReportRestriction.CreateReportRestriction();
                            restriction.MetaColumnGUID = restr.MetaColumnGUID;
                            subModel.Restrictions.Add(restriction);
                        }
                        if (!subModel.Restriction.Contains(restriction.Pattern))
                        {
                            if (!string.IsNullOrEmpty(subModel.Restriction)) subModel.Restriction += "\r\nAND ";
                            subModel.Restriction += restriction.Pattern;
                        }
                        restriction.DisplayNameEl = restr.DisplayNameEl;
                        restriction.PivotPosition = PivotPosition.Row;
                        restriction.CopyForPrompt(restr);
                    }
                }
                if (SubModelsSetAggr && SubModelsSetRestr)
                {
                    foreach (var restr in AggregateRestrictions.Where(i => i.MetaColumn != null && i.MetaColumn.MetaTable != null && i.MetaColumn.MetaTable.LINQSourceGUID == subModel.SourceGUID))
                    {
                        //propagate restrictions
                        var restriction = subModel.AggregateRestrictions.FirstOrDefault(i => i.MetaColumnGUID == restr.MetaColumnGUID);
                        if (restriction == null)
                        {
                            restriction = ReportRestriction.CreateReportRestriction();
                            restriction.MetaColumnGUID = restr.MetaColumnGUID;
                            subModel.AggregateRestrictions.Add(restriction);
                        }
                        if (!subModel.AggregateRestriction.Contains(restriction.Pattern))
                        {
                            if (!string.IsNullOrEmpty(subModel.AggregateRestriction)) subModel.AggregateRestriction += "\r\nAND ";
                            subModel.AggregateRestriction += restriction.Pattern;
                        }
                        restriction.DisplayNameEl = restr.DisplayNameEl;
                        restriction.PivotPosition = restr.PivotPosition;
                        restriction.CopyForPrompt(restr);
                    }
                }

                //clear sort
                foreach (var el in subModel.Elements) el.SortOrder = "";

                subModel.InitReferences();
            }

            //Current sub-tables                    
            if (LINQSubTables == null) LINQSubTables = new List<MetaTable>();
            var currentSubTables = LINQSubTables.ToList();
            LINQSubTables.Clear();

            var noSQLtables = FromTables.Where(i => !i.IsSQL).ToList();
            if (ExecTableJoins != null)
            {
                //Add other No SQL tables involved in Joins...
                foreach (var join in ExecTableJoins)
                {
                    if (!join.LeftTable.IsSQL && !noSQLtables.Contains(join.LeftTable)) noSQLtables.Add(join.LeftTable);
                }
            }

            foreach (var table in noSQLtables)
            {
                var subTable = currentSubTables.FirstOrDefault(i => i.GUID == table.GUID);
                if (subTable == null) subTable = new MetaTable() { GUID = table.GUID };

                subTable.Name = table.Name;
                subTable.Model = this;
                subTable.Source = table.Source;
                subTable.NoSQLTable = null;
                subTable.TemplateName = table.TemplateName;
                subTable.CacheDuration = table.CacheDuration;
                //Init default parameters
                subTable.InitParameters();

                if (subTable.IsMongoDb && SubModelsSetRestr && subTable.GetBoolValue(MetaTable.ParameterNameMongoSync, true))
                {
                    initMongoStagesScript(table, subTable);
                }

                LINQSubTables.Add(subTable);
            }
        }

        [XmlIgnore]
        private bool _resultTableAvailable = false;

        private async Task<DataTable> GetModelResultTableAsync(Dictionary<string, ReportModel> runningModels)
        {
            return await Task.Run(() =>
            {
                ResultTable = null;
                _resultTableAvailable = false;
                MaxRowsReached = false;
                MaxRowsLimit = 0;
                MaxRowsOfModel = false;
                var source = Source;
                BuildQuery();
                if (FromTables != null)
                {
                    fillResultTableFromDatabase(runningModels);
                    //Rename columns
                    foreach (var element in Elements)
                    {
                        var newName = element.MetaColumn.Name.Replace("\"", "\\\"");
                        if (ResultTable.Columns.IndexOf(newName) == -1) ResultTable.Columns[element.SQLColumnName].ColumnName = newName;
                    }
                    ResultTable.TableName = FromTables[0].LINQResultName;
                    _resultTableAvailable = true;
                }
                else
                {
                    throw new Exception("No elements selected for this model");
                }
                return ResultTable;
            });
        }

        private async Task<DataTable> GetNoSQLResultTableAsync(MetaTable subTable, Dictionary<string, MetaTable> runningSubTables)
        {
            return await Task.Run(() =>
            {
                DataTable dataTable = null;

                //Check if we can use a data table from another sub-table
                checkRunningSubTables(subTable, runningSubTables);

                if (subTable.NoSQLTable == null)
                {
                    subTable.Log = Report;
                    subTable.NoSQLModel = this;
                    var table = subTable.Source.MetaData.Tables.FirstOrDefault(i => i.GUID == subTable.GUID);
                    if (table != null)
                    {
                        Report.LogMessage("Model '{0}': Building No SQL Table '{1}'", Name, subTable.Name);

                        if (subTable.NoSQLCacheTable != null && subTable.CacheDuration > 0 && DateTime.Now < subTable.LoadDate.AddSeconds(subTable.CacheDuration))
                        {
                            Report.LogMessage("Model '{0}': Using cache table loaded at {1} for '{2}'", Name, subTable.LoadDate, subTable.Name);
                            dataTable = subTable.NoSQLCacheTable;
                        }
                        else
                        {
                            if (string.IsNullOrEmpty(subTable.DefinitionScript)) subTable.DefinitionScript = table.DefinitionScript;
                            if (!string.IsNullOrEmpty(subTable.LoadScript))
                            {
                                dataTable = subTable.BuildNoSQLTable(false);
                                RazorHelper.CompileExecute(subTable.LoadScript, subTable);
                            }
                            else
                            {
                                dataTable = subTable.BuildNoSQLTable(true);
                            }
                            subTable.NoSQLCacheTable = dataTable;
                            subTable.LoadDate = DateTime.Now;
                        }

                        //Thread.Sleep(5000); //For DEV

                        dataTable.TableName = subTable.LINQResultName;
                        subTable.NoSQLTable = dataTable;
                    }
                }
                return dataTable;
            });
        }

        bool fillResultTableFromDatabase(Dictionary<string, ReportModel> runningModels)
        {
            bool isMaster = false;
            //Normal SQL
            try
            {
                if (string.IsNullOrEmpty(Connection.FullConnectionString)) throw new Exception("The connection string is not defined for this Model.");
                _command = null;

                //Check if we can use a data table from another model
                checkRunningModels(Sql, runningModels);

                if (ResultTable == null)
                {
                    isMaster = true; //This model is the master for the Result table
                    DbConnection connection = null;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    connection = Connection.GetOpenConnection();
                    logSlowStep("Opening the connection", watch);

                    try
                    {
                        if (connection is OdbcConnection) _command = ((OdbcConnection)connection).CreateCommand();
                        else if (connection is SqlConnection) _command = ((SqlConnection)connection).CreateCommand();
                        else if (connection is MySqlConnector.MySqlConnection) _command = ((MySqlConnector.MySqlConnection)connection).CreateCommand();
                        else if (connection is OracleConnection) _command = ((OracleConnection)connection).CreateCommand();
                        else if (connection is NpgsqlConnection) _command = ((NpgsqlConnection)connection).CreateCommand();
                        else if (connection is SQLiteConnection) _command = ((SQLiteConnection)connection).CreateCommand();
                        else _command = ((OleDbConnection)connection).CreateCommand();

                        _command.CommandTimeout = (CommandTimeout == -1 ? Connection.CommandTimeout : CommandTimeout);
                        executePrePostStatement(Source.PreSQL, "Pre", Source.Name, Source.IgnorePrePostError, Source);
                        executePrePostStatements(true);
                        executePrePostStatement(PreSQL, "Pre", Name, IgnorePrePostError, this);
                        logSlowStep("Pre SQL", watch);

                        if (!IsSubModel) Report.LogMessage("Model '{0}': Executing main query...", Name);
                        else Report.LogMessage("Model '{0}': Executing query for sub-model '{1}'...", MasterModel.Name, Name);
                        _command.CommandText = Sql;

                        if (PrintQuery || Report.PrintQueries)
                        {
                            Report.LogMessage("Model '{0}' SQL Query:\r\n{1}\r\n", Name, Sql);
                        }

                        DbDataAdapter adapter = null;
                        if (connection is OdbcConnection) adapter = new OdbcDataAdapter((OdbcCommand)_command);
                        else if (connection is SqlConnection) adapter = new SqlDataAdapter((SqlCommand)_command);
                        else if (connection is MySqlConnector.MySqlConnection) adapter = new MySqlConnector.MySqlDataAdapter((MySqlConnector.MySqlCommand)_command);
                        else if (connection is OracleConnection) adapter = new OracleDataAdapter((OracleCommand)_command);
                        else if (connection is NpgsqlConnection) adapter = new NpgsqlDataAdapter((NpgsqlCommand)_command);
                        else if (connection is SQLiteConnection) adapter = new SQLiteDataAdapter((SQLiteCommand)_command);
                        else adapter = new OleDbDataAdapter((OleDbCommand)_command);
                        ResultTable = new DataTable();
                        if (Connection.MaxRows > 0)
                        {
                            TaskDatabaseHelper.FillMaxRows(adapter, ResultTable, Connection.MaxRows);
                            if (ResultTable.Rows.Count >= Connection.MaxRows)
                            {
                                MaxRowsReached = true;
                                MaxRowsLimit = Connection.MaxRows;
                                Report.LogMessage("Model '{0}': Maximum number of rows of the connection reached ({1}), the other rows are not loaded.", Name, Connection.MaxRows);
                            }
                        }
                        else adapter.Fill(ResultTable);
                        logSlowStep($"Main query and reading of the {ResultTable.Rows.Count} rows", watch);
                        handleDateOnlyColumns();
                        if (connection is SQLiteConnection && dateTimeColumnNames.Any()) handleSQLLiteDateTime();
                        logSlowStep("Conversion of the date columns", watch);

                        executePrePostStatement(PostSQL, "Post", Name, IgnorePrePostError, this);
                        executePrePostStatements(false);
                        executePrePostStatement(Source.PostSQL, "Post", Source.Name, Source.IgnorePrePostError, Source);
                        logSlowStep("Post SQL", watch);
                    }
                    finally
                    {
                        connection.Close();
                        _command = null;
                    }
                }
            }
            catch (Exception ex)
            {
                var error = string.Format("Unexpected error when executing the following SQL statement:\r\n{0}\r\n\r\nError detail:\r\n{1}", Sql, ex.Message);
                //query stopped by a timeout (not cancelled by the user): the message says what to do, before the detail kept for the logs and the audit
                if (!Report.Cancel && Helper.IsQueryTimeout(ex))
                {
                    Report.HasQueryTimeout = true;
                    error = Report.Translate(Report.QueryTimeoutMessage) + "\r\n\r\n" + error;
                }
                throw new Exception(error);
            }

            return isMaster;
        }

        /// <summary>
        /// Build the ResultTable for the model
        /// </summary>
        public async Task FillResultTableAsync(Dictionary<string, ReportModel> runningModels, Dictionary<string, MetaTable> runningSubTables)
        {
            PrepareResultTable();
            await FillPreparedResultTableAsync(runningModels, runningSubTables);
        }

        /// <summary>
        /// Build the ResultTable for the model after PrepareResultTable()
        /// </summary>
        public async Task FillPreparedResultTableAsync(Dictionary<string, ReportModel> runningModels, Dictionary<string, MetaTable> runningSubTables)
        {
            if (Source.IsNoSQL && !string.IsNullOrEmpty(LINQSelect) && !Report.Cancel)
            {
                await fillLINQResultTableAsync(runningModels, runningSubTables);
            }
            else if (!string.IsNullOrEmpty(Sql) && !Report.Cancel)
            {
                FetchResultTable(runningModels);
                if (Report.Cancel) return;
                CompleteResultTable();
                return;
            }

            ExecutionDuration = Convert.ToInt32((DateTime.Now - ExecutionDate).TotalSeconds);
            Progression = 70; //70% after getting result set
        }

        /// <summary>
        /// True if the model is filled by a SQL query (not a LINQ query): after PrepareResultTable(), the query can be executed by FetchResultTable() on another thread, in parallel with the queries of other models
        /// </summary>
        [XmlIgnore]
        public bool IsSQLFill => !(Source.IsNoSQL && !string.IsNullOrEmpty(LINQSelect)) && !string.IsNullOrEmpty(Sql);

        bool _fetchIsMaster = false;

        /// <summary>
        /// First step of the ResultTable: Pre-load script and SQL of the model. It reads and sets elements and restrictions that may be shared with other models (reference model): do not call it in parallel with other models.
        /// </summary>
        public void PrepareResultTable()
        {
            Progression = 0;
            ExecutionDuration = 0;
            ExecutionDate = DateTime.Now;
            MaxRowsReached = false;
            MaxRowsLimit = 0;
            MaxRowsOfModel = false;
            Pages.Clear();

            //Pre-load script
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (!Source.IsNoSQL) ExecuteLoadScript(PreLoadScript, "Pre load script", this);
            logSlowStep("Pre load script", watch);

            ExecutionError = "";

            BuildQuery();
            //Building the SQL reads the restrictions, it may load their enumerated lists
            logSlowStep("Building of the SQL (restrictions and their enumerated lists)", watch);
            Progression = 5; //5% after building SQL

            //A value in the place the engine does not read (Value1 on an enumerated list, EnumValues without list) is ignored: say it
            if (!IsSubModel)
            {
                foreach (var restriction in ExecutionRestrictions.Union(ExecutionAggregateRestrictions))
                {
                    var message = restriction.IgnoredEnumValueMessage;
                    if (message != null) Report.LogMessage("Model '{0}': Warning: {1}", Name, message);
                }
                logSlowStep("Check of the values of the restrictions", watch);
            }

            ResultTable = null;
            _command = null;
            //State of the elements read by FetchResultTable(): the elements may be shared with other models (reference model) and changed by their PrepareResultTable() while the query runs
            _preparedShare = ShareResultTable && !Elements.Exists(i => i.IsEnum && i.ShowAllEnums);
            _preparedDateTimeColumns = Elements.Where(i => i.TypeEl == ColumnType.DateTime).Select(i => i.SQLColumnName).ToList();
            _fillTime = DateTime.Now - ExecutionDate;
        }

        bool? _preparedShare = null;
        List<string> _preparedDateTimeColumns = null;

        /// <summary>
        /// Sets again the state of the elements and restrictions of the model (references, SQL column names, sort orders), as done by BuildQuery(). Elements and restrictions may be shared with other models through a reference model: called before completing a model whose SQL was built before the SQL of other models.
        /// </summary>
        public void RestoreElementsState()
        {
            InitReferences();
            SetColumnsName();
            UpdateFinalSortOrders();
        }

        //Time spent by the model in PrepareResultTable() and FetchResultTable(): the ExecutionDuration does not count the time waiting for the other models
        TimeSpan _fillTime;

        async Task fillLINQResultTableAsync(Dictionary<string, ReportModel> runningModels, Dictionary<string, MetaTable> runningSubTables)
        {
            //No SQL = LINQ
            try
            {
                ExecResultTables = new Dictionary<string, DataTable>();
                var tasks = new List<Task>();
                //Tables execution
                foreach (var subModel in LINQSubModels)
                {
                    //Pre-load script
                    ExecuteLoadScript(subModel.PreLoadScript, "Pre load script", subModel);

                    tasks.Add(subModel.GetModelResultTableAsync(runningModels));
                }

                foreach (var subTable in LINQSubTables)
                {
                    tasks.Add(GetNoSQLResultTableAsync(subTable, runningSubTables));
                }

                //Wait for the result tables
                await Task.WhenAll(tasks);

                foreach (var subModel in LINQSubModels)
                {
                    ExecResultTables.Add(subModel.ResultTable.TableName, subModel.ResultTable);
                    if (subModel.MaxRowsReached)
                    {
                        MaxRowsReached = true;
                        MaxRowsLimit = Math.Max(MaxRowsLimit, subModel.MaxRowsLimit);
                    }
                }

                foreach (var subTable in LINQSubTables)
                {
                    ExecResultTables.Add(subTable.NoSQLTable.TableName, subTable.NoSQLTable);
                }

                var loadScript = LoadScript ?? LINQLoadScript;
                if (PrintQuery || Report.PrintQueries)
                {
                    Report.LogMessage("Model '{0}' LINQ Query:\r\n{1}\r\n", Name, loadScript);
                }

                //Finally LINQ query
                RazorHelper.CompileExecute(loadScript, this);

                handleEnums();
            }
            catch (Exception ex)
            {
                throw new Exception(string.Format("Got unexpected error when building NoSQL Table:\r\n{0}\r\n{1}", ex.Message, ex.StackTrace));
            }
        }

        /// <summary>
        /// Second step of the ResultTable of a SQL model (IsSQLFill): executes the query of the model (Pre/Post SQL included) and loads the rows. It only uses the SQL and the connection of the model, so the queries of several models can be fetched in parallel.
        /// </summary>
        public void FetchResultTable(Dictionary<string, ReportModel> runningModels)
        {
            var start = DateTime.Now;
            ResultTable = null;
            _resultTableAvailable = false;
            try
            {
                _fetchIsMaster = fillResultTableFromDatabase(runningModels);
            }
            finally
            {
                _fillTime += DateTime.Now - start;
                _preparedShare = null;
                _preparedDateTimeColumns = null;
            }
        }

        /// <summary>
        /// Duration in seconds above which a step of the loading of a result table is written in the execution messages (0 to never write it), to find the slow step of a model
        /// </summary>
        public static double SlowStepSeconds = 2;

        /// <summary>
        /// Writes the duration of a step of the loading of the result table if it is slow, and restarts the watch for the next step
        /// </summary>
        void logSlowStep(string step, System.Diagnostics.Stopwatch watch)
        {
            if (SlowStepSeconds > 0 && watch.Elapsed.TotalSeconds >= SlowStepSeconds && Report != null)
            {
                Report.LogMessage("Model '{0}': {1}: {2} s.", Name, step, watch.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            }
            watch.Restart();
        }

        /// <summary>
        /// Last step of the ResultTable of a SQL model, after FetchResultTable(): maximum number of records, enumerated lists and Post-load script. Like PrepareResultTable(), do not call it in parallel with other models.
        /// </summary>
        public void CompleteResultTable()
        {
            var start = DateTime.Now;
            //Check maximum number of records
            if (MaxNumberOfRecords > 0 && ResultTable.Rows.Count > MaxNumberOfRecords)
            {
                while (ResultTable.Rows.Count > MaxNumberOfRecords) ResultTable.Rows.RemoveAt(MaxNumberOfRecords);
            }
            //The 'Maximum number of records' of the model is reached (LIMIT in the SQL): the result is partial, as for the limit of the connection
            //A short list sorted by the SQL (e.g. the 50 last contracts, the top 200 holders) is a top N by design, not a partial result
            //A longer sorted list stays a partial result, but its rows are the first ones in the order of the SQL (see MaxRowsOrderBy)
            var topN = MaxNumberOfRecords > 0 && MaxNumberOfRecords < 1000 && SqlOrderByClause != null;
            if (!topN && MaxNumberOfRecords > 0 && ResultTable.Rows.Count >= MaxNumberOfRecords && (!MaxRowsReached || MaxNumberOfRecords < MaxRowsLimit))
            {
                MaxRowsReached = true;
                MaxRowsLimit = MaxNumberOfRecords;
                MaxRowsOfModel = true;
                if (!IsSubModel) Report.LogMessage("Model '{0}': Maximum number of records of the model reached ({1}), the other rows are not loaded.", Name, MaxNumberOfRecords);
            }

            //If enum, set enum values directly in the table, only for master model
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (_fetchIsMaster && !IsSubModel) handleEnums();
            logSlowStep("Display values of the enumerated lists", watch);

            ExecuteLoadScript(LoadScript, "Post load script", this);
            logSlowStep("Post load script", watch);
            _resultTableAvailable = true;

            ExecutionDuration = Convert.ToInt32((_fillTime + (DateTime.Now - start)).TotalSeconds);
            Progression = 70; //70% after getting result set
        }

        void handleDateOnlyColumns()
        {
            //Convert DateOnly and TimeOnly columns (e.g. returned by Npgsql for PostgreSQL date/time columns) to DateTime, the type expected by the engine (sort, charts, navigation)
            var columns = ResultTable.Columns.Cast<DataColumn>().Where(i => i.DataType == typeof(DateOnly) || i.DataType == typeof(TimeOnly)).ToList();
            foreach (var col in columns)
            {
                var newCol = new DataColumn(col.ColumnName + "_seal_tmp", typeof(DateTime));
                ResultTable.Columns.Add(newCol);
                foreach (DataRow row in ResultTable.Rows)
                {
                    var val = row[col];
                    if (val is DateOnly d) row[newCol] = d.ToDateTime(TimeOnly.MinValue);
                    else if (val is TimeOnly t) row[newCol] = new DateTime(1899, 12, 30).Add(t.ToTimeSpan()); //Day 0 of OLE Automation dates
                }
                var name = col.ColumnName;
                var ordinal = col.Ordinal;
                ResultTable.Columns.Remove(col);
                newCol.ColumnName = name;
                newCol.SetOrdinal(ordinal);
            }
        }

        //SQL column names of the DateTime elements (taken by PrepareResultTable() when the query is fetched on another thread)
        List<string> dateTimeColumnNames => _preparedDateTimeColumns ?? Elements.Where(i => i.TypeEl == ColumnType.DateTime).Select(i => i.SQLColumnName).ToList();

        void handleSQLLiteDateTime()
        {
            DataTable newTable = new DataTable();
            var dtColumns = dateTimeColumnNames;

            // Copy the schema (excluding the datetime column you want to modify)
            foreach (DataColumn col in ResultTable.Columns)
            {
                if (dtColumns.Contains(col.ColumnName))
                    newTable.Columns.Add(col.ColumnName, typeof(DateTime));
                else
                    newTable.Columns.Add(col.ColumnName, col.DataType);
            }

            // Copy and convert the data
            foreach (DataRow row in ResultTable.Rows)
            {
                DataRow newRow = newTable.NewRow();

                foreach (DataColumn col in ResultTable.Columns)
                {
                    if (dtColumns.Contains(col.ColumnName))
                    {
                        // Parse string to DateTime safely
                        if (DateTime.TryParse(row[col].ToString(), out DateTime parsedDate))
                            newRow[col.ColumnName] = parsedDate;
                        else
                            newRow[col.ColumnName] = DBNull.Value;  // or handle error
                    }
                    else
                    {
                        newRow[col.ColumnName] = row[col];
                    }
                }

                newTable.Rows.Add(newRow);
            }
            ResultTable = newTable;
        }


        void handleEnums()
        {
            bool hasEnum = false;
            List<ReportElement> specialSortByPositionElements = new List<ReportElement>();

            //Lists loaded on demand: the list is never loaded as a whole, so the labels of the identifiers present in the result are loaded now (one query per list)
            foreach (var element in Elements.Where(i => i.IsEnum && i.EnumEL.IsLoadOnDemand))
            {
                if (Report.Cancel) return;
                DataColumn col = ResultTable.Columns[element.SQLColumnName];
                if (col == null) continue;
                var ids = new HashSet<string>();
                foreach (DataRow row in ResultTable.Rows)
                {
                    if (!row.IsNull(col)) ids.Add(row[col].ToString());
                }
                element.EnumEL.EnsureValues(ids);
            }

            foreach (var element in Elements)
            {
                if (element.IsEnum)
                {
                    lock (ResultTable)
                    {
                        hasEnum = true;
                        DataColumn col = ResultTable.Columns[element.SQLColumnName];
                        DataColumn newcol = new DataColumn("_seal_dummy_temp_col_", typeof(string));
                        ResultTable.Columns.Add(newcol);

                        foreach (DataRow row in ResultTable.Rows)
                        {
                            //to sort by position, we add 6 digits as a prefix
                            if (element.IsSorted && element.EnumEL.UsePosition && !specialSortByPositionElements.Contains(element)) specialSortByPositionElements.Add(element);
                            row[newcol] = element.GetEnumSortValue(row[col].ToString(), false);
                        }
                        ResultTable.Columns.Remove(col);
                        newcol.ColumnName = element.SQLColumnName;
                    }
                }
            }

            if (Report.Cancel) return;

            if (hasEnum)
            {
                //this re-sort the result with enum values...
                DataView dv = new DataView(ResultTable, null, execOrderByNameClause.ToString(), DataViewRowState.CurrentRows);
                ResultTable = dv.ToTable();

                if (Report.Cancel) return;

                //remove the 6 digits used for special sort
                foreach (var element in specialSortByPositionElements)
                {
                    DataColumn col = ResultTable.Columns[element.SQLColumnName];
                    foreach (DataRow row in ResultTable.Rows)
                    {
                        string newValue = row[col].ToString();
                        if (newValue.Length > 5) row[col] = newValue.Substring(6);
                    }
                }
            }
        }

        /// <summary>
        /// Translate the enum using the Enum context
        /// </summary>
        public string EnumDisplayValue(MetaEnum me, string id, bool forRestriction = false)
        {
            string result = me.GetDisplayValue(id, Connection, forRestriction);
            if (me.Translate) result = Report.TranslateEnumValue(me, result);
            return result;
        }

        /// <summary>
        /// Invert the rows and the columns of all DataTables of the pages generated
        /// </summary>
        public void InvertDataTables()
        {
            foreach (ResultPage page in Pages)
            {
                if (Report.Cancel) break;

                if (page.DataTable.Lines.Count > 0 && !page.DataTable.InvertDone)
                {
                    ResultTable newTable = new ResultTable();
                    for (int i = 0; i < page.DataTable.Lines[0].Length; i++)
                    {
                        ResultCell[] newLine = new ResultCell[page.DataTable.Lines.Count];
                        for (int j = 0; j < page.DataTable.Lines.Count; j++)
                        {
                            newLine[j] = page.DataTable.Lines[j][i];
                        }
                        newTable.Lines.Add(newLine);
                    }

                    //Revert start row and column
                    newTable.BodyStartRow = page.DataTable.BodyStartColumn;
                    newTable.BodyStartColumn = page.DataTable.BodyStartRow;
                    //Calculate body end
                    for (int i = 0; i < page.DataTable.Lines[0].Length; i++)
                    {
                        if (!page.DataTable.Lines[0][i].IsTotal) newTable.BodyEndRow++;
                    }
                    page.DataTable = newTable;
                    page.DataTable.InvertDone = true;
                }
            }
        }

        /// <summary>
        /// Returns a model restriction from its name
        /// </summary>
        public ReportRestriction GetRestrictionByName(string name)
        {
            return Restrictions.FirstOrDefault(i => i.DisplayNameEl.ToLower() == name.ToLower());
        }


        const string InternalLink = "<span class='external-navigation fa-solid fa-right-to-bracket'></span>";
        const string ExternalLink = "<span class='external-navigation fa-solid fa-up-right-from-square'></span>";
        /// <summary>
        /// HTML Navigation for the report result: the attribute 'navigation' of a cell, or the HTML of the menu itself if serverSide is true
        /// </summary>
        public string GetNavigation(ReportView view, ResultCell cell, bool serverSide = false)
        {
            string navigation = "";
            if (Report.GenerateHTMLDisplay || serverSide)
            {
                foreach (var link in cell.GetNavigationLinks(view))
                {
                    var secondLink = "";
                    bool newWindow = false;
                    if (Report.SecurityContext != null && !string.IsNullOrEmpty(Report.WebUrl) && (link.Type == NavigationType.Drill || link.Type == NavigationType.SubReport))
                    {
                        //Second link for drill or subreport
                        var profile = Report.SecurityContext.Profile;

                        var executionMode = profile.ExecutionMode;
                        if (executionMode == ExecutionMode.Default) executionMode = Report.SecurityContext.DefaultGroup.ExecutionMode;
                        if (executionMode != ExecutionMode.AlwaysNewWindow)
                        {
                            secondLink = (executionMode == ExecutionMode.NewWindow ? InternalLink : ExternalLink);
                            if (executionMode == ExecutionMode.NewWindow) newWindow = true;
                        }
                        else
                        {
                            newWindow = true;
                        }
                    }
                    navigation += string.Format("<li nav='{0}' nw='{3}'><a class='dropdown-item' href='#'>{1}{2}</a></li>", link.FullHref, link.Text, secondLink, newWindow);
                }
                navigation = string.IsNullOrEmpty(navigation) ? "" : (serverSide ? navigation : string.Format(" navigation=\"{0}\"", System.Web.HttpUtility.HtmlAttributeEncode(navigation)));
            }
            return navigation;
        }

        /// <summary>
        /// Return a result table value from a column name
        /// </summary>
        public object GetResultTableValue(int row, string columName)
        {
            object result = null;
            var element = Elements.FirstOrDefault(i => i.SQLColumn == columName);
            if (element != null && ResultTable != null) result = ResultTable.Rows[row][element.SQLColumnName];
            return result;
        }
    }
}
