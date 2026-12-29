//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Linq;
using System.Text;
using System.Xml.Serialization;
using System.ComponentModel;
using Seal.Helpers;
using System.Globalization;
using System.Collections.Generic;
#if WINDOWS
using Seal.Forms;
using System.Drawing.Design;
using DynamicTypeDescriptor;
#endif


namespace Seal.Model
{
    /// <summary>
    /// A report element is a column to display in a report. A report element is a child of a MetaColumn.
    /// </summary>
#if WINDOWS
    [ClassResource(BaseName = "DynamicTypeDescriptorApp.Properties.Resources", KeyPrefix = "ReportElement_")]
#endif
    public class ReportElement : MetaColumn
    {
        /// <summary>
        /// Sort keyword for an automatic ascendant sort
        /// </summary>
        public const string kAutomaticAscSortKeyword = "Automatic Ascendant";
        /// <summary>
        /// Sort keyword for an automatic descendant sort
        /// </summary>
        public const string kAutomaticDescSortKeyword = "Automatic Descendant";
        /// <summary>
        /// Sort keyword when the element is not sorted
        /// </summary>
        public const string kNoSortKeyword = "Not sorted";
        /// <summary>
        /// Sort keyword for an ascendant sort
        /// </summary>
        public const string kAscendantSortKeyword = "Ascendant";
        /// <summary>
        /// Sort keyword for a descendant sort
        /// </summary>
        public const string kDescendantSortKeyword = "Descendant";

        /// <summary>
        /// Special GUID used to clear the enumerated list of the element
        /// </summary>
        public const string kClearEnumGUID = "CLEAR";


#if WINDOWS
        #region Editor

        /// <summary>
        /// Update editor attributes in the property grid
        /// </summary>
        protected override void UpdateEditorAttributes()
        {
            if (_dctd != null)
            {
                //Disable all properties
                foreach (var property in Properties) property.SetIsBrowsable(false);

                //Then enable
                GetProperty("SQL").SetIsBrowsable(true);
                GetProperty("ForceAggregate").SetIsBrowsable(PivotPosition != PivotPosition.Data);
                GetProperty("TypeEd").SetIsBrowsable(true);
                if (!Model.IsSubModel)
                {
                    GetProperty("DisplayNameEl").SetIsBrowsable(true);
                    GetProperty("SortOrder").SetIsBrowsable(true);
                    GetProperty("AggregateFunction").SetIsBrowsable(PivotPosition == PivotPosition.Data && !MetaColumn.IsAggregate);
                    GetProperty("ShowSubTotals").SetIsBrowsable(PivotPosition == PivotPosition.Row);
                    GetProperty("EmptyRepeated").SetIsBrowsable(PivotPosition == PivotPosition.Row);

                    GetProperty("AggregateFunction").SetIsBrowsable(PivotPosition == PivotPosition.Data && !MetaColumn.IsAggregate);
                    var canTotal = PivotPosition == PivotPosition.Data || (PivotPosition == PivotPosition.Row && IsNumeric);
                    GetProperty("TotalAggregateFunction").SetIsBrowsable(canTotal);
                    GetProperty("ShowTotal").SetIsBrowsable(canTotal);
                    GetProperty("TotalLabel").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("CellScript").SetIsBrowsable(true);
                    GetProperty("NavigationScript").SetIsBrowsable(true);
                    GetProperty("CalculationOption").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("EnumGUIDEL").SetIsBrowsable(true);
                    GetProperty("CssClassEl").SetIsBrowsable(true);
                    GetProperty("CssStyleEl").SetIsBrowsable(true);
                    GetProperty("CssTitle").SetIsBrowsable(true);
                    GetProperty("SetNullToZero").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("ShowAllEnums").SetIsBrowsable(IsEnum && PivotPosition != PivotPosition.Data);
                    GetProperty("ContainsHtml").SetIsBrowsable(true);
                    GetProperty("MaxDisplayLength").SetIsBrowsable(!IsNumeric && !IsDateTime);
                    GetProperty("InsertPosition").SetIsBrowsable(true);

                    GetProperty("Format").SetIsBrowsable(!IsEnum && (TypeEd == ColumnType.DateTime || TypeEd == ColumnType.Numeric || Type == ColumnType.Default));
                    GetProperty("NumericStandardFormat").SetIsBrowsable(!IsEnum && IsNumeric && (TypeEd == ColumnType.Numeric || Type == ColumnType.Default));
                    GetProperty("DateTimeStandardFormat").SetIsBrowsable(!IsEnum && IsDateTime && (TypeEd == ColumnType.DateTime || Type == ColumnType.Default));

                    GetProperty("SerieDefinition").SetIsBrowsable(PivotPosition == PivotPosition.Row || PivotPosition == PivotPosition.Column);
                    GetProperty("EChartsSerie").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("ChartJSSerie").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("PlotlySerie").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("ScottPlotSerie").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    //FUTURE GetProperty("XAxisType").SetIsBrowsable(PivotPosition == PivotPosition.Row || PivotPosition == PivotPosition.Column || PivotPosition == PivotPosition.Data);
                    GetProperty("YAxisType").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("SerieSortOrder").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("SerieSortType").SetIsBrowsable(PivotPosition == PivotPosition.Data);
                    GetProperty("AxisUseValues").SetIsBrowsable((PivotPosition == PivotPosition.Row || PivotPosition == PivotPosition.Column) && (IsNumeric || IsDateTime));

                    //Read only
                    GetProperty("Format").SetIsReadOnly((IsNumeric && NumericStandardFormat != NumericStandardFormat.Custom) || (IsDateTime && DateTimeStandardFormat != DateTimeStandardFormat.Custom));
                    GetProperty("TotalAggregateFunction").SetIsReadOnly(ShowTotal == ShowTotal.No);
                    //FUTURE GetProperty("XAxisType").SetIsReadOnly(!IsSerie || _serieDefinition == SerieDefinition.SplitterBoth);
                    GetProperty("YAxisType").SetIsReadOnly(!IsSerie);
                    GetProperty("SerieSortOrder").SetIsReadOnly(!IsSerie || _serieSortType == SerieSortType.None);
                    GetProperty("SerieSortType").SetIsReadOnly(!IsSerie);
                    GetProperty("AxisUseValues").SetIsReadOnly(SerieDefinition != SerieDefinition.Axis);
                    GetProperty("CalculationOption").SetIsReadOnly(!IsNumeric);
                }
                GetProperty("SQL").SetDisplayName(IsSQL ? "Custom SQL" : "Custom expression");
                GetProperty("SQL").SetDescription(IsSQL ? "If not empty, overwrite the default SQL used for the element in the SELECT statement." : "If not empty, overwrite the default LINQ Expression used for the element in the SELECT LINQ query.");

                //Description override (semantic layer): shown in the Advanced category, just below Custom SQL
                var descriptionProperty = GetProperty("Description");
                descriptionProperty.SetIsBrowsable(true);
                descriptionProperty.SetCategory("Advanced");
                descriptionProperty.SetDisplayName("Description");
                descriptionProperty.SetDescription("If not empty, overwrites the description of the element (used by the AI agent and shown as a tooltip on the result table header). If empty, the description of the column is used.");
                descriptionProperty.CategoryId = 5;
                descriptionProperty.PropertyId = 2;

                TypeDescriptor.Refresh(this);
            }
        }
        #endregion

#endif
        /// <summary>
        /// Create a report element with a GUID
        /// </summary>
        /// <returns></returns>
        public static ReportElement Create()
        {
            return new ReportElement() { GUID = Guid.NewGuid().ToString() };
        }

        /// <summary>
        /// True if the element has an enumerated list
        /// </summary>
        public bool IsEnum
        {
            get
            {
                if (PivotPosition == PivotPosition.Data && IsCount) return false;
                return (EnumEL != null);
            }
        }

        /// <summary>
        /// True if the element is for numeric values
        /// </summary>
        public bool IsNumeric
        {
            get
            {
                if (PivotPosition == PivotPosition.Data && IsCount) return true;
                return (TypeEl == ColumnType.Numeric);
            }
        }

        /// <summary>
        /// True if the element is for text values
        /// </summary>
        public bool IsText
        {
            get
            {
                if (PivotPosition == PivotPosition.Data && IsCount) return false;
                return (TypeEl == ColumnType.Text || TypeEl == ColumnType.UnicodeText);
            }
        }

        /// <summary>
        /// True if the element is for Date Time values
        /// </summary>
        public bool IsDateTime
        {
            get
            {
                if (PivotPosition == PivotPosition.Data && IsCount) return false;
                return (TypeEl == ColumnType.DateTime);
            }
        }

        /// <summary>
        /// True if the element has a Count or Count Distinct aggregate
        /// </summary>
        public bool IsCount
        {
            get
            {
                return AggregateFunction == AggregateFunction.Count || AggregateFunction == AggregateFunction.CountDistinct;
            }
        }

        /// <summary>
        /// Depending on the element type, set default aggreate functions: AggregateFunction, TotalAggregateFunction
        /// </summary>
        public void SetDefaults()
        {
            //Default aggregate
            if (IsEnum)
            {
                AggregateFunction = AggregateFunction.Count;
            }
            else if (IsNumeric)
            {
                AggregateFunction = AggregateFunction.Sum;
            }
            else if (IsDateTime)
            {
                AggregateFunction = AggregateFunction.Max;
                TotalAggregateFunction = AggregateFunction.Max;
            }
            else
            {
                AggregateFunction = AggregateFunction.Count;
            }
        }

#if WINDOWS
        [Browsable(false)]
#endif
        private PivotPosition _pivotPosition = PivotPosition.Row;
        /// <summary>
        /// Position of the element in the Cross Table: Row, Column, Page or Data 
        /// </summary>
        public PivotPosition PivotPosition
        {
            get { return _pivotPosition; }
            set { _pivotPosition = value; }
        }

        /// <summary>
        /// Name of the element when displayed in result tables or restrictions
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Definition"), DisplayName("\tName"), Description("Name of the element when displayed in result tables or restrictions."), Id(1, 1)]
        [TypeConverter(typeof(CustomNameConverter))]
#endif
        [XmlIgnore]
        public string DisplayNameEl
        {
            get
            {
                if (!string.IsNullOrEmpty(DisplayName)) return DisplayName;
                return RawDisplayName;
            }
            set
            {
                DisplayName = value;
                if (MetaColumn != null && RawDisplayName == DisplayName) DisplayName = "";
            }
        }

        /// <summary>
        /// Name of the element with the model name
        /// </summary>
        [XmlIgnore]
        public string DisplayNameWithModel
        {
            get
            {
                return Model != null ? string.Format("{0} ({1})", DisplayNameEl, Model.Name) : DisplayNameEl;
            }
        }

        /// <summary>
        /// Name of the element translated
        /// </summary>
        [XmlIgnore]
        public string DisplayNameElTranslated
        {
            get
            {
                return Report.TranslateElement(this, DisplayNameEl);
            }
        }

        /// <summary>
        /// Sort order in the result tables. Page elements are sorted first, then Row, Column and Data elements.
        /// </summary>
#if WINDOWS
        [DefaultValue(kAutomaticAscSortKeyword)]
        [Category("Definition"), DisplayName("Sort order"), Description("Sort order in the result tables. Page elements are sorted first, then Row, Column and Data elements."), Id(2, 1)]
        [TypeConverter(typeof(SortOrderConverter))]
#endif
        public string SortOrder { get; set; } = kAutomaticAscSortKeyword;

        /// <summary>
        /// Data type of the column
        /// </summary>
#if WINDOWS
        [DefaultValue(ColumnType.Default)]
        [Category("Options"), DisplayName("Data type"), Description("Data type of the column."), Id(1, 3)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public ColumnType TypeEd
        {
            get { return _type; }
            set
            {
                if (Type != value && _dctd != null)
                {
                    Type = value;
                    _numericStandardFormat = NumericStandardFormat.Default;
                    _datetimeStandardFormat = DateTimeStandardFormat.Default;
                    SetStandardFormat();
                }
                else Type = value;
                UpdateEditorAttributes();  
            }
        }

        /// <summary>
        /// If true, a line showing sub-totals is added to the main data table when the value of the element changes
        /// </summary>
#if WINDOWS
        [Category("Options"), DisplayName("Show sub-totals"), Description("If true, a line showing sub-totals is added to the main data table when the value of the element changes."), Id(2, 3)]
        [DefaultValue(false)]
#endif
        public bool ShowSubTotals { get; set; } = false;

        /// <summary>
        /// Final type of the element
        /// </summary>
        [XmlIgnore]
        public ColumnType TypeEl
        {
            get
            {
                if (_type == ColumnType.Default && !IsCommonRestrictionValue) return MetaColumn.Type;
                return _type;
            }
        }

        /// <summary>
        /// IIf true, column values are not repeated if they have the same values.
        /// </summary>
#if WINDOWS
        [Category("Options"), DisplayName("Empty if repeated"), Description("If true, column values are not repeated if they have the same values."), Id(3, 3)]
        [DefaultValue(false)]
#endif
        public bool EmptyRepeated { get; set; } = false;


        /// <summary>
        /// Final format of the element
        /// </summary>
        [XmlIgnore]
        public string FormatEl
        {
            get
            {
                SetStandardFormat();
                if (IsCommonRestrictionValue) return Format;

                string result = Format;
                if (string.IsNullOrEmpty(result)) result = MetaColumn.Format;
                if (string.IsNullOrEmpty(result))
                {
                    if (IsNumeric) result = Source.Repository.Configuration.NumericFormat;
                    else if (IsDateTime) result = Source.Repository.Configuration.DateTimeFormat;
                    else result = "0";
                }
                if (string.IsNullOrEmpty(result)) result = "0";
                return result;
            }
        }

        /// <summary>
        /// True is the element has a time format
        /// </summary>
        [XmlIgnore]
        public bool HasTimeEl
        {
            get
            {
                if (!IsDateTime) return false;
                return Helper.HasTimeFormat(DateTimeStandardFormat, FormatEl);
            }
        }

        /// <summary>
        /// Display value of the element
        /// </summary>
        public string ElementDisplayValue(object value)
        {
            if (value == null) return "";
            if (value is IFormattable)
            {
                string result = value.ToString();
                try
                {
                    result = ((IFormattable)value).ToString(FormatEl, Report.ExecutionView.CultureInfo);
                }
                catch { }
                return result;
            }
            return value.ToString();
        }

        /// <summary>
        /// True if the element is sorted
        /// </summary>
        [XmlIgnore]
        public bool IsSorted
        {
            get { return SortOrder != kNoSortKeyword && !string.IsNullOrEmpty(SortOrder); }
        }

        /// <summary>
        /// Get the sort value for an enumerated list
        /// </summary>
        public string GetEnumSortValue(string enumValue, bool useDisplayValue)
        {
            string result = enumValue;
            MetaEnum en = EnumEL;

            bool elementSortPosition = (IsSorted && en.UsePosition);
            MetaEV value = null;
            int position = -1;
            if (useDisplayValue)
            {
                var values = en.GetValues(Model.Connection);
                value = values.FirstOrDefault(i => i.DisplayValue == enumValue);
                if (value != null) position = values.LastIndexOf(value);
            }
            else value = en.FindValue(enumValue, Model.Connection, out position);

            if (value != null)
            {
                string sortPrefix = elementSortPosition ? string.Format("{0:000000}", position) : "";
                result = sortPrefix + Model.EnumDisplayValue(en, value.Id);
            }
            else
            {
                string sortPrefix = elementSortPosition ? "000000" : "";
                result = sortPrefix + result;
            }
            return result;
        }

        /// <summary>
        /// Final sort order of the element
        /// </summary>
        [XmlIgnore]
        public string FinalSortOrder { get; set; }

        /// <summary>
        /// Final sort as integer (without ASC or DESC)
        /// </summary>
        [XmlIgnore]
        public int FinalSort
        {
            get
            {
                int result = 99999;
                if (FinalSortOrder != null && FinalSortOrder.Contains(" ") && !int.TryParse(FinalSortOrder.Split(' ')[0], out result)) result = 99999;
                return result;
            }
        }

        AggregateFunction _aggregateFunction = AggregateFunction.Sum;
        /// <summary>
        /// Aggregate function applied to the Data element
        /// </summary>
#if WINDOWS
        [DefaultValue(AggregateFunction.Sum)]
        [Category("Data options"), DisplayName("Aggregate"), Description("Aggregate function applied to the Data element."), Id(1, 4)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public AggregateFunction AggregateFunction
        {
            get { return _aggregateFunction; }
            set { _aggregateFunction = value; UpdateEditorAttributes(); }
        }

        CalculationOption _calculationOption = CalculationOption.No;
        /// <summary>
        /// For numeric Data elements, define calculation option applied on the element in the table
        /// </summary>
#if WINDOWS
        [DefaultValue(CalculationOption.No)]
        [Category("Data options"), DisplayName("Calculation option"), Description("For numeric Data elements, define calculation option applied on the element in the table."), Id(2, 4)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public CalculationOption CalculationOption
        {
            get { return _calculationOption; }
            set
            {
                if (Source != null && _calculationOption != value)
                {
                    if (value != CalculationOption.No && (string.IsNullOrEmpty(Format) || NumericStandardFormat == NumericStandardFormat.Default)) NumericStandardFormat = NumericStandardFormat.Percentage0;
                    else if (value == CalculationOption.No && (NumericStandardFormat == NumericStandardFormat.Percentage0 || NumericStandardFormat == NumericStandardFormat.Percentage1 || NumericStandardFormat == NumericStandardFormat.Percentage2))
                    {
                        Format = "";
                        NumericStandardFormat = NumericStandardFormat.Default;
                    }
                }
                _calculationOption = value;
                UpdateEditorAttributes();  
            }
        }

        ShowTotal _showTotal = ShowTotal.No;
        /// <summary>
        /// For Data elements, add a row or a column showing the total of the element in the table. 'Show only total' means that the columns containing the values of the element will be hidden in the table, only the column containing the total of the element is displayed. For numeric Row elements, only 'Column' is supported: the values of the column are summed as displayed in the total row, so it must not be set if a value is repeated on several rows.
        /// </summary>
#if WINDOWS
        [DefaultValue(ShowTotal.No)]
        [Category("Data options"), DisplayName("Show total"), Description("For Data elements, add a row or a column showing the total of the element in the table. 'Show only total' means that the columns containing the values of the element will be hidden in the table, only the column containing the total of the element is displayed. For numeric Row elements, only 'Column' is supported: the values of the column are summed as displayed in the total row, so it must not be set if a value is repeated on several rows."), Id(3, 4)]
        [TypeConverter(typeof(ShowTotalConverter))]
#endif
        public ShowTotal ShowTotal
        {
            get { return _showTotal; }
            set
            {
                _showTotal = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// True if the element has a value in the total row of the table: a Data element or a numeric Row element with a total per column
        /// </summary>
        [XmlIgnore]
        public bool HasColumnTotal
        {
            get
            {
                if (PivotPosition == PivotPosition.Row) return ShowTotal == ShowTotal.Column && IsNumeric;
                return PivotPosition == PivotPosition.Data && (ShowTotal == ShowTotal.Column || ShowTotal == ShowTotal.RowColumn || ShowTotal == ShowTotal.RowColumnHidden);
            }
        }

        /// <summary>
        /// Label for the total title cell. If empty, the default label is used.
        /// </summary>
#if WINDOWS
        [Category("Data options"), DisplayName("Total label"), Description("Label for the total title cell. If empty, the default label is used."), Id(4, 4)]
        [DefaultValue("")]
#endif
        public string TotalLabel { get; set; } = "";

        /// <summary>
        /// Aggregate function applied for the totals
        /// </summary>
#if WINDOWS
        [DefaultValue(AggregateFunction.Sum)]
        [Category("Data options"), DisplayName("Total aggregate"), Description("Aggregate function applied for the totals."), Id(4, 4)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public AggregateFunction TotalAggregateFunction { get; set; } = AggregateFunction.Sum;

        //Charts
        SerieDefinition _serieDefinition = SerieDefinition.None;
        /// <summary>
        /// Defines how the element is used in the chart. Row or Column elements can be either Axis or Splitter (to create a serie for each splitter value).
        /// </summary>
#if WINDOWS
        [DefaultValue(SerieDefinition.None)]
        [Category("Chart"), DisplayName("Serie Definition"), Description("Defines how the element is used in the chart. Row or Column elements can be either Axis or Splitter (to create a serie for each splitter value)."), Id(1, 2)]
        [TypeConverter(typeof(SerieDefinitionConverter))]
#endif
        public SerieDefinition SerieDefinition
        {
            get { return _serieDefinition; }
            set
            {
                _serieDefinition = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// True is the element defines a Serie
        /// </summary>
        public bool IsSerie
        {
            get { return _eChartsSerie != EChartsSerieDefinition.None || _chartJSSerie != ChartJSSerieDefinition.None || _plotlySerie != PlotlySerieDefinition.None || _scottPlotSerie != ScottPlotSerieDefinition.None; }
        }

        /// <summary>
        /// For Numeric or Date Time axis, if true, the element values are used for the axis, otherwise axis values are linear. This feature does not work for all types of chart.
        /// </summary>
#if WINDOWS
        [DefaultValue(true)]
        [Category("Chart"), DisplayName("Use values for axis"), Description("For Numeric or Date Time axis, if true, the element values are used for the axis, otherwise axis values are linear. This feature does not work for all types of chart."), Id(2, 2)]
#endif
        public bool AxisUseValues { get; set; } = true;


        ChartJSSerieDefinition _chartJSSerie = ChartJSSerieDefinition.None;
        /// <summary>
        /// Definition of the serie for the element in the Chart JS chart
        /// </summary>
#if WINDOWS
        [DefaultValue(ChartJSSerieDefinition.None)]
        [Category("Chart"), DisplayName("Chart JS serie"), Description("Definition of the serie for the element in the Chart JS chart."), Id(2, 2)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public ChartJSSerieDefinition ChartJSSerie
        {
            get { return _chartJSSerie; }
            set
            {
                _chartJSSerie = value;
                UpdateEditorAttributes();
            }
        }


        ScottPlotSerieDefinition _scottPlotSerie = ScottPlotSerieDefinition.None;
        /// <summary>
        /// Definition of the serie for the element in the Chart JS chart
        /// </summary>
#if WINDOWS
        [DefaultValue(ScottPlotSerieDefinition.None)]
        [Category("Chart"), DisplayName("Scott Plot serie"), Description("Definition of the serie for the element in the Scott Plot chart."), Id(3, 2)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public ScottPlotSerieDefinition ScottPlotSerie
        {
            get { return _scottPlotSerie; }
            set
            {
                _scottPlotSerie = value;
                UpdateEditorAttributes();
            }
        }

        EChartsSerieDefinition _eChartsSerie = EChartsSerieDefinition.None;
        /// <summary>
        /// Definition of the serie for the element in the ECharts chart
        /// </summary>
#if WINDOWS
        [DefaultValue(EChartsSerieDefinition.None)]
        [Category("Chart"), DisplayName("ECharts serie"), Description("Definition of the serie for the element in the ECharts chart."), Id(4, 2)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public EChartsSerieDefinition EChartsSerie
        {
            get { return _eChartsSerie; }
            set
            {
                _eChartsSerie = value;
                UpdateEditorAttributes();
            }
        }

        PlotlySerieDefinition _plotlySerie = PlotlySerieDefinition.None;
        /// <summary>
        /// Definition of the serie for the element in the Plotly chart
        /// </summary>
#if WINDOWS
        [DefaultValue(PlotlySerieDefinition.None)]
        [Category("Chart"), DisplayName("Plotly serie"), Description("Definition of the serie for the element in the Plotly chart."), Id(5, 2)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public PlotlySerieDefinition PlotlySerie
        {
            get { return _plotlySerie; }
            set
            {
                _plotlySerie = value;
                UpdateEditorAttributes();
            }
        }

        private SerieSortType _serieSortType = SerieSortType.Y;
        /// <summary>
        /// Defines how the serie is sorted in the chart
        /// </summary>
#if WINDOWS
        [DefaultValue(SerieSortType.Y)]
        [Category("Chart"), DisplayName("Sort type"), Description("Defines how the serie is sorted in the chart."), Id(6, 2)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public SerieSortType SerieSortType
        {
            get { return _serieSortType; }
            set
            {
                _serieSortType = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// Defines if the serie is sorted ascending or descending in the chart
        /// </summary>
#if WINDOWS
        [DefaultValue(PointSortOrder.Ascending)]
        [Category("Chart"), DisplayName("Sort order"), Description("Defines if the serie is sorted ascending or descending in the chart."), Id(7, 2)]
        [TypeConverter(typeof(NamedEnumConverter))]
#endif
        public PointSortOrder SerieSortOrder { get; set; } = PointSortOrder.Ascending;


        /// <summary>
        /// Not used (FUTURE). Definition of the X axis of the serie (Primary or Secondary).
        /// </summary>
#if WINDOWS
        [DefaultValue(AxisType.Primary)]
        [Category("Chart"), DisplayName("X axis type"), Description("Definition of the X axis of the serie (Primary or Secondary)."), Id(8, 2)]
#endif
        public AxisType XAxisType { get; set; } = AxisType.Primary;

        /// <summary>
        /// Definition of the Y axis of the serie (Primary or Secondary)
        /// </summary>
#if WINDOWS
        [DefaultValue(AxisType.Primary)]
        [Category("Chart"), DisplayName("Y axis type"), Description("Definition of the Y axis of the serie (Primary or Secondary)."), Id(9, 2)]
#endif
        public AxisType YAxisType { get; set; } = AxisType.Primary;

        /// <summary>
        /// GUID of the MetaColumn of the element
        /// </summary>
#if WINDOWS
        [Browsable(false)]
#endif
        public string MetaColumnGUID { get; set; }

        /// <summary>
        /// Helper to change the column of the element
        /// </summary>
        public void ChangeColumnGUID(string guid)
        {
            _metaColumn = null;
            MetaColumnGUID = guid;
            _type = ColumnType.Default;
            _numericStandardFormat = NumericStandardFormat.Default;
            _datetimeStandardFormat = DateTimeStandardFormat.Default;
            _displayName = "";
            _name = null;
        }

        MetaColumn _metaColumn = null;

        /// <summary>
        /// The MetaColumn of the element
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public MetaColumn MetaColumn
        {
            get
            {
                if (_metaColumn == null && !string.IsNullOrEmpty(MetaColumnGUID))
                {
                    if (Model != null && Model.IsSQLModel) _metaColumn = Model.Table.Columns.FirstOrDefault(i => i.GUID == MetaColumnGUID);
                    else if (Source != null && Source.MetaData != null) _metaColumn = Source.MetaData.GetColumnFromGUID(MetaColumnGUID);
                }
                return _metaColumn;
            }
            set
            {
                _metaColumn = value;
            }
        }

        /// <summary>
        /// Change the source of the element, set MetColumn to NULL
        /// </summary>
        public void SetSourceReference(MetaSource source)
        {
            _metaColumn = null;
            _source = source;
        }

        /// <summary>
        /// Effective business description of the element: its own if set, otherwise the description of the underlying MetaColumn. Shown as a tooltip on the result table header.
        /// </summary>
        [XmlIgnore]
        public string EffectiveDescription
        {
            get
            {
                if (!string.IsNullOrEmpty(Description)) return Description;
                return MetaColumn?.Description;
            }
        }

        /// <summary>
        /// Display name of the MetaColumn
        /// </summary>
        public string RawDisplayName
        {
            get
            {
                if (MetaColumn != null && PivotPosition == PivotPosition.Data && AggregateFunction != AggregateFunction.Sum && !MetaColumn.IsAggregate) return string.Format("{0} {1}", Report.Translate(Helper.GetEnumDescription(typeof(AggregateFunction), AggregateFunction) + " of"), _report.Repository.TranslateColumn(MetaColumn));
                else if (MetaColumn != null) return MetaColumn.DisplayName;
                return "";
            }
        }


        /// <summary>
        /// Custom SQL or LINQ expression of the element
        /// </summary>
        protected string _SQL;
        /// <summary>
        /// If not empty, overwrite the default SQL or LINQ Expression used for the element in the SELECT statement
        /// </summary>
#if WINDOWS
        [Category("Advanced"), DisplayName("Custom SQL"), Description("If not empty, overwrite the default SQL used for the element in the SELECT statement."), Id(1, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Sql)]
        public string SQL
        {
            get { return _SQL; }
            set { _SQL = value; }
        }

        /// <summary>
        /// If not empty, the script is executed to calculate custom cell value and CSS
        /// </summary>
#if WINDOWS
        [Category("Advanced"), DisplayName("Cell script"), Description("If not empty, the script is executed to calculate custom cell value and CSS."), Id(3, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string CellScript { get; set; }

        /// <summary>
        /// Optional Razor Script executed if script navigation links have been added in the CellScript
        /// </summary>
#if WINDOWS
        [Category("Advanced"), DisplayName("Cell navigation script"), Description("Optional Razor Script executed if script navigation links have been added in the 'Cell script'."), Id(4, 5)]
        [Editor(typeof(TemplateTextEditor), typeof(UITypeEditor))]
        [DefaultValue("")]
#endif
        [SealCode(ReportCodeLevel.Scripts)]
        public string NavigationScript { get; set; }

        /// <summary>
        /// If defined, the enumerated list is used for the display and for sorting
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Advanced"), DisplayName("Custom enumerated list"), Description("If defined, the enumerated list is used for the display and for sorting."), Id(5, 5)]
        [TypeConverter(typeof(MetaEnumConverter))]
#endif
        public string EnumGUIDEL
        {
            get { return _enumGUID; }
            set
            {
                _enumGUID = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// CSS Classes applied to the cell values of the result HTML Table. Bootstrap classes may be used.
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Advanced"), DisplayName("Css classes"), Description("Additional CSS Classes applied the cell values of the result HTML Table. Bootstrap classes may be used. Use 'cell-numeric-DYNAMIC' to handle numeric negative and positive values. If empty, the default value comes from the column."), Id(6, 5)]
        [TypeConverter(typeof(CssClassConverter))]
#endif
        public string CssClassEl
        {
            get { return CssClass; }
            set
            {
                CssClass = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// CSS Styles applied to the cell values of the result HTML Table.
        /// </summary>
#if WINDOWS
        [DefaultValue(null)]
        [Category("Advanced"), DisplayName("Css styles"), Description("Additional CSS Styles applied the cell values of the result HTML Table. If empty, the default value comes from the column."), Id(6, 5)]
        [TypeConverter(typeof(CssStyleConverter))]
#endif
        public string CssStyleEl
        {
            get { return CssStyle; }
            set
            {
                CssStyle = value;
                UpdateEditorAttributes();
            }
        }

        /// <summary>
        /// If True, the CSS Styles and Classes are also applied to the cell titles.
        /// </summary>
#if WINDOWS
        [DefaultValue(false)]
        [Category("Advanced"), DisplayName("Apply Css to title"), Description("If True, the CSS Styles and Classes are also applied to the cell titles"), Id(6, 5)]
#endif
        public bool CssTitle { get; set; } = false;
        /// <summary>
        /// Serialize CssTitle only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeCssTitle() { return CssTitle; }


        /// <summary>
        /// If Yes, it indicates that the element is an aggregate even it is set in a dimension (Page/Row/Column). By default, the metacolumn flag 'Is aggregate' is used. This flag impacts the build of the GROUP BY Clause.
        /// </summary>
#if WINDOWS
        [DefaultValue(YesNoDefault.Default)]
        [Category("Advanced"), DisplayName("Force aggregrate"), Description("If Yes, it indicates that the element is an aggregate even it is set in a dimension (Page/Row/Column). By default, the metacolumn flag 'Is aggregate' is used. This flag impacts the build of the GROUP BY Clause."), Id(6, 5)]
#endif
        public YesNoDefault ForceAggregate { get; set; } = YesNoDefault.Default;
        /// <summary>
        /// Serialize ForceAggregate only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeForceAggregate() { return ForceAggregate != YesNoDefault.Default; }


        /// <summary>
        /// If Yes, empty cells are set to 0.
        /// </summary>
#if WINDOWS
        [DefaultValue(false)]
        [Category("Advanced"), DisplayName("Set empty cells to zero"), Description("If True, empty cells are set to 0."), Id(7, 5)]
#endif
        public bool SetNullToZero { get; set; } = false;
        /// <summary>
        /// Serialize SetNullToZero only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeSetNullToZero() { return SetNullToZero; }

        /// <summary>
        /// If Yes, all the values defined in the enumerated list will be shown in the tables, even if the value is not the database Result Set.
        /// </summary>
#if WINDOWS
        [DefaultValue(false)]
        [Category("Advanced"), DisplayName("Show all enum values"), Description("If True, all the values defined in the enumerated list will be shown in the tables, even if the value is not the database Result Set."), Id(8, 5)]
#endif
        public bool ShowAllEnums { get; set; } = false;
        /// <summary>
        /// Serialize ShowAllEnums only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeShowAllEnums() { return ShowAllEnums; }

        /// <summary>
        /// If True, the value contains HTML tags.
        /// </summary>
#if WINDOWS
        [DefaultValue(false)]
        [Category("Advanced"), DisplayName("Contains HTML"), Description("If True, the value contains HTML tags."), Id(9, 5)]
#endif
        [SealCode(ReportCodeLevel.Scripts)] //names and values rendered without encoding
        public bool ContainsHtml { get; set; } = false;
        /// <summary>
        /// Serialize ContainsHtml only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeContainsHtml() { return ContainsHtml; }

        /// <summary>
        /// Maximum number of characters of a value displayed in the report result (HTML views). A longer value is cut on a word and ended by '…'. 0 means no limit. The exports (Excel, CSV) and the scripts keep the full value.
        /// </summary>
#if WINDOWS
        [DefaultValue(0)]
        [Category("Options"), DisplayName("Max display length"), Description("Maximum number of characters of a value displayed in the report result (HTML views): a longer value is cut on a word and ended by '…'. 0 means no limit. The exports (Excel, CSV) keep the full value. Not applied if the value contains HTML or is set by a cell script."), Id(4, 3)]
#endif
        public int MaxDisplayLength { get; set; } = 0;
        /// <summary>
        /// Serialize MaxDisplayLength only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeMaxDisplayLength() { return MaxDisplayLength > 0; }


        /// <summary>
        /// The position in Page, Row, Column, Data of the element inserted if the model is used as a reference model. A value of 0 means to add the element at the end. A negative value can be specified to indicate the position from the last element (e.g. -1 means the position before the last element).
        /// </summary>
#if WINDOWS
        [DefaultValue(0)]
        [Category("Advanced"), DisplayName("Insert position"), Description("The position in Page, Row, Column, Data of the element inserted if the model is used as a reference model. A value of 0 means to add the element at the end. A negative value can be specified to indicate the position from the last element (e.g. -1 means the position before the last element)."), Id(10, 5)]
#endif
        public int InsertPosition { get; set; } = 0;
        /// <summary>
        /// Serialize InsertPosition only if not the default value
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public bool ShouldSerializeInsertPosition() { return InsertPosition != 0; }


        /// <summary>
        /// CSS Classes applied to the cell values of the result HTML Table. 
        /// </summary>
        public string FinalCssClass
        {
            get
            {
                if (!string.IsNullOrEmpty(CssClassEl)) return CssClassEl;
                if (MetaColumn != null) return MetaColumn.CssClass;
                return "";
            }
        }

        /// <summary>
        /// CSS Style applied to the cell values of the result HTML Table. 
        /// </summary>
        public string FinalCssStyle
        {
            get
            {
                if (!string.IsNullOrEmpty(CssStyleEl)) return CssStyleEl;
                if (MetaColumn != null) return MetaColumn.CssStyle;
                return "";
            }
        }

        /// <summary>
        /// True if the element definition contains already the aggregate
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public bool IsAggregateEl
        {
            get
            {
                if (ForceAggregate == YesNoDefault.Yes) return true;
                if (ForceAggregate == YesNoDefault.No) return false;
                if (MetaColumn != null) return MetaColumn.IsAggregate;
                return false;
            }
        }

        /// <summary>
        /// True is the lement is not an aggregate
        /// </summary>
        public bool IsNotAggregate
        {
            get
            {
                return PivotPosition != PivotPosition.Data && !IsAggregateEl;
            }
        }

        /// <summary>
        /// True is the element is a common restriction
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public bool IsCommonRestrictionValue
        {
            get
            {
                return string.IsNullOrEmpty(MetaColumnGUID);
            }
        }

        /// <summary>
        /// True is the element is a common value
        /// </summary>
        [XmlIgnore]
        public bool IsCommonValue = false;

        /// <summary>
        /// Final enumerated list of the element
        /// </summary>
        [XmlIgnore]
        public MetaEnum EnumEL
        {
            get
            {
                MetaEnum result = null;
                if (_enumGUID == kClearEnumGUID) return null;
                if (Enum != null) result = Enum;
                else if (IsCommonRestrictionValue) return null;

                if (result == null) result = MetaColumn.Enum;
                if (result != null && result.IsDynamic && !result.IsLoadOnDemand && result.Values.Count == 0 && string.IsNullOrEmpty(result.Error))
                {
                    result.RefreshEnum();
                }
                return result;
            }
        }

        /// <summary>
        /// List of values of the element enum
        /// </summary>
        [XmlIgnore]
        public List<MetaEV> MetaEnumValuesEL
        {
            get
            {
                if (EnumEL == null) return null;
                return EnumEL.GetValues(Model.Connection);
            }
        }

        //Translated descriptions of the enumerated values by display value (value of the result cells): built when the values change and empty if the list has no description
        Dictionary<string, string> _enumValueDescriptions = null;
        MetaEnum _enumValueDescriptionsEnum = null;
        int _enumValueDescriptionsCount = -1;

        /// <summary>
        /// Translated description of the enumerated value having this display value (e.g. the value of a result cell). Empty if the element is not an enumerated list or if the value has no description.
        /// </summary>
        public string GetEnumValueDescription(string displayValue)
        {
            if (string.IsNullOrEmpty(displayValue) || Model == null) return "";
            var en = EnumEL;
            if (en == null) return "";
            var values = en.GetValues(Model.Connection);
            if (_enumValueDescriptions == null || _enumValueDescriptionsEnum != en || _enumValueDescriptionsCount != values.Count)
            {
                var descriptions = new Dictionary<string, string>();
                if (values.Exists(i => !string.IsNullOrEmpty(i.Description)))
                {
                    foreach (var value in values.Where(i => !string.IsNullOrEmpty(i.Description)))
                    {
                        var display = Model.EnumDisplayValue(en, value.Id);
                        if (display != null && !descriptions.ContainsKey(display)) descriptions.Add(display, Model.Report.TranslateEnumValueDescription(en, value.Description));
                    }
                }
                _enumValueDescriptions = descriptions;
                _enumValueDescriptionsEnum = en;
                _enumValueDescriptionsCount = values.Count;
            }
            return _enumValueDescriptions.TryGetValue(displayValue, out var result) ? result : "";
        }

        /// <summary>
        /// SQL of the MetaColumn
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public string RawSQLColumn
        {
            get
            {
                if (!IsSQL) return RawLINQColumnName;

                if (IsCommonRestrictionValue) return Name;

                string result = MetaColumn.Name;
                if (PivotPosition == PivotPosition.Data && !MetaColumn.IsAggregate)
                {
                    //aggregate
                    result = (AggregateFunction == AggregateFunction.CountDistinct ? string.Format("Count(Distinct {0})", result) : string.Format("{0}({1})", AggregateFunction, result));
                }
                return result;
            }
        }

        /// <summary>
        /// Final SQL of the element
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public string SQLColumn
        {
            get
            {
                return !string.IsNullOrEmpty(_SQL) ? _SQL : RawSQLColumn;
            }
        }

        private string _SQLColumnName;
        /// <summary>
        /// SQL Column name of the element
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public string SQLColumnName
        {
            get { return string.IsNullOrEmpty(_SQLColumnName) && !IsCommonRestrictionValue ? MetaColumn.Name : _SQLColumnName; }
            set { _SQLColumnName = value; }
        }



        /// <summary>
        /// LINQ Select Column name of the element
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public new string RawLINQColumnName
        {
            get
            {
                var converter = "String";
                if (IsDateTime) converter = "DateTime";
                else if (IsNumeric) converter = "Double";

                string result;
                if (IsNotAggregate)
                {
                    result = string.Format("Helper.To{0}({1}[{2}])", converter, MetaColumn.MetaTable.LINQResultName, Helper.QuoteCSharp(Name ?? MetaColumn.Name));
                }
                else
                {
                    //aggregate
                    if (AggregateFunction == AggregateFunction.Count) result = "g.Count()";
                    else if (AggregateFunction == AggregateFunction.CountDistinct) result = "g.Distinct().Count()";
                    else
                    {
                        string aggr = AggregateFunction == AggregateFunction.Avg ? "Average" : string.Format("{0}", AggregateFunction);
                        result = string.Format("g.{0}(i => Helper.To{1}(i.{2}[{3}]))", aggr, converter, MetaColumn.MetaTable.LINQResultName, Helper.QuoteCSharp(Name ?? MetaColumn.Name));
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// LINQ Select Column name of the element
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public string LINQColumnName
        {
            get { return string.IsNullOrEmpty(_SQL) ? RawLINQColumnName : string.Format("({0})", _SQL); }

        }

        /// <summary>
        /// LINQ Select Column name of the element
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public string LINQSelectColumnName
        {
            get
            {
                var converter = "String";
                if (!IsEnum)
                {
                    if (IsDateTime) converter = "DateTime";
                    else if (IsNumeric) converter = "Double";
                }
                return string.Format("Convert.To{0}({1}[{2}])", converter, MetaColumn.MetaTable.LINQResultName, Helper.QuoteCSharp(Name ?? MetaColumn.Name));
            }
        }
        /// <summary>
        /// Current report
        /// </summary>
        protected Report _report;
        /// <summary>
        /// Current report
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public Report Report
        {
            get { return _report; }
            set { _report = value; }
        }

        /// <summary>
        /// Current model
        /// </summary>
        protected ReportModel _model;
        /// <summary>
        /// Current model
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public ReportModel Model
        {
            get { return _model; }
            set { _model = value; }
        }

        /// <summary>
        /// True if navigation occured
        /// </summary>
        [XmlIgnore, Browsable(false)]
        public bool IsForNavigation = false;

        /// <summary>
        /// D3 Format for a charts
        /// </summary>
        public string GetD3Format(CultureInfo culture)
        {
            //try to convert from .net to d3 format... from https://github.com/mbostock/d3/wiki/Formatting
            if (IsNumeric)
            {
                string format = FormatEl;
                if (format == "0" || format == "N" || format == "D" || format == "G") return ".0f";
                else if (format == "N0" || format == "D0" || format == "G0") return ",.0f";
                else if (format == "N1" || format == "D1" || format == "G1") return ",.1f";
                else if (format == "N2" || format == "D2" || format == "G2") return ",.2f";
                else if (format == "N3" || format == "D3" || format == "G3") return ",.3f";
                else if (format == "N4" || format == "D4" || format == "G4") return ",.4f";
                else if (format == "N5" || format == "D5" || format == "G5") return ",.5f";
                else if (format == "N6" || format == "D6" || format == "G6") return ",.6f";
                else if (format == "N7" || format == "D7" || format == "G7") return ",.7f";
                else if (format == "N8" || format == "D8" || format == "G8") return ",.8f";
                else if (format == "P0") return ",.0%";
                else if (format == "P1") return ",.1%";
                else if (format == "P2") return ",.2%";
                else if (format == "P3") return ",.3%";
                else if (format == "P4") return ",.4%";
                else if (format == "P5") return ",.5%";
                else if (format == "P6") return ",.6%";
                else if (format == "P7") return ",.7%";
                else if (format == "P8") return ",.8%";
                else if (format == "C0") return "$,.0f";
                else if (format == "C1") return "$,.1f";
                else if (format == "C2") return "$,.2f";
                else if (format == "C3") return "$,.3f";
                else if (format == "C4") return "$,.4f";
                else if (format == "C5") return "$,.5f";
                else if (format == "C6") return "$,.6f";
                else if (format == "C7") return "$,.7f";
                else if (format == "C8") return "$,.8f";
            }
            else if (IsDateTime)
            {
                string format = FormatEl;
                if (format == "d") format = culture.DateTimeFormat.ShortDatePattern;
                else if (format == "D") format = culture.DateTimeFormat.LongDatePattern;
                else if (format == "t") format = culture.DateTimeFormat.ShortTimePattern;
                else if (format == "T") format = culture.DateTimeFormat.LongTimePattern;
                else if (format == "g") format = culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.ShortTimePattern;
                else if (format == "G") format = culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.LongTimePattern;
                else if (format == "f") format = culture.DateTimeFormat.LongDatePattern + " " + culture.DateTimeFormat.ShortTimePattern;
                else if (format == "F") format = culture.DateTimeFormat.LongDatePattern + " " + culture.DateTimeFormat.LongTimePattern;

                StringBuilder result = new StringBuilder();
                for (int i = 0; i < format.Length; i++)
                {
                    if (Helper.FindReplacePattern(format, ref i, "dddd", "%A", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "ddd", "%a", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "dd", "%d", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "d", "%e", result)) continue;

                    if (Helper.FindReplacePattern(format, ref i, "MMMM", "%B", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "MMM", "%b", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "MM", "%m", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "M", "%m", result)) continue;

                    if (Helper.FindReplacePattern(format, ref i, "yyyy", "%Y", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "yyy", "%Y", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "yy", "%y", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "y", "%y", result)) continue;

                    if (Helper.FindReplacePattern(format, ref i, "HH", "%H", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "H", "%H", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "hh", "%I", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "h", "%I", result)) continue;

                    if (Helper.FindReplacePattern(format, ref i, "mm", "%M", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "m", "%M", result)) continue;

                    if (Helper.FindReplacePattern(format, ref i, "ss", "%S", result)) continue;
                    if (Helper.FindReplacePattern(format, ref i, "s", "%S", result)) continue;

                    if (Helper.FindReplacePattern(format, ref i, "FFF", "%L", result)) continue;
                    result.Append(format[i]);
                }
                return result.ToString().Replace("/", culture.DateTimeFormat.DateSeparator);
            }
            return "g";
        }

        /// <summary>
        /// Moment JS Format for the chart
        /// </summary>
        public string GetMomentJSFormat(CultureInfo culture)
        {
            return Helper.ToMomentJSFormat(culture, FormatEl);
        }

        /// <summary>
        /// Moment JS Format for the chart
        /// </summary>
        public string GetDateFnsFormat(CultureInfo culture)
        {
            return Helper.ToDateFnsFormat(culture, FormatEl);
        }

        /// <summary>
        /// Excel Format of the element
        /// </summary>
        public string GetExcelFormat(CultureInfo culture)
        {
            //try to convert from .net to Excel format... 
            string format = FormatEl;
            if (IsNumeric)
            {
                if (format == "N1" || format == "D1") return "#,##0.0";
                else if (format == "N2" || format == "D2") return "#,##0.00";
                else if (format == "N3" || format == "D3") return "#,##0.000";
                else if (format == "N4" || format == "D4") return "#,##0.0000";
                else if (format == "N5" || format == "D5") return "#,##0.00000";
                else if (format == "N6" || format == "D6") return "#,##0.000000";
                else if (format == "N7" || format == "D7") return "#,##0.0000000";
                else if (format == "N8" || format == "D8") return "#,##0.00000000";
                else if (format.StartsWith("N") || format.StartsWith("D")) return "#,##0";
                else if (format == "P1") return "0.0%";
                else if (format == "P2") return "0.00%";
                else if (format == "P3") return "0.00%";
                else if (format == "P4") return "0.0000%";
                else if (format == "P5") return "0.00000%";
                else if (format == "P6") return "0.000000%";
                else if (format == "P7") return "0.0000000%";
                else if (format == "P8") return "0.00000000%";
                else if (format.StartsWith("P")) return "0%";
                else if (format == "C1") return "$ #,##0.0";
                else if (format == "C2") return "$ #,##0.00";
                else if (format == "C3") return "$ #,##0.000";
                else if (format == "C4") return "$ #,##0.0000";
                else if (format == "C5") return "$ #,##0.00000";
                else if (format == "C6") return "$ #,##0.000000";
                else if (format == "C7") return "$ #,##0.0000000";
                else if (format == "C8") return "$ #,##0.00000000";
                else if (format.StartsWith("C")) return "$ #,##0";
                else if (format.StartsWith("N") || format.StartsWith("D") || format.StartsWith("E") || format.StartsWith("F") || format.StartsWith("G") || format.StartsWith("H")) return "";
            }
            else if (IsDateTime)
            {
                if (format == "d") return culture.DateTimeFormat.ShortDatePattern;
                else if (format == "D") return culture.DateTimeFormat.LongDatePattern;
                else if (format == "t") return culture.DateTimeFormat.ShortTimePattern;
                else if (format == "T") return culture.DateTimeFormat.LongTimePattern;
                else if (format == "g") return culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.ShortTimePattern;
                else if (format == "G") return culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.LongTimePattern;
                else if (format == "f") return culture.DateTimeFormat.LongDatePattern + " " + culture.DateTimeFormat.ShortTimePattern;
                else if (format == "F") return culture.DateTimeFormat.LongDatePattern + " " + culture.DateTimeFormat.LongTimePattern;
                else if (format == "g") return culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.ShortTimePattern;
            }
            return FormatEl;
        }
    }
}

