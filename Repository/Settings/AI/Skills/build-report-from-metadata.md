# Build a report from metadata (default report type)

Load this skill whenever the user asks to **create, build, save, modify or generate a
report** and the query does **not** require raw SQL: lists, search reports,
totals/counts/averages by dimension, date filters, cross-tabs, charts, maps, tabs,
cards, KPIs, dashboards… Aggregation, grouping and date filtering are native
metadata capabilities — never a reason to fall back to SQL.

> Raw SQL (window functions, CTEs, UNION, a query supplied by the user):
> `build-report-from-sql`. MongoDB / NoSQL sources: `build-nosql-report`.

You can build **any** Seal report. Learn Seal like a developer: find an example,
check the classes and the view parameters, write, test, fix. The only limit is
your authorization level (SQL and scripts are refused above it: build the report
without them, or tell the user that an administrator must grant a higher level).

## Method

0. Call `report_check_model_type` with the request and follow its recommendation.
1. **Data**: `datasource_list` (MetaSourceGUID), `datasource_get_detail` (column
   GUIDs, enumerated lists, joins). `database_get_sample_values` for filter values.
2. **Find an example** for a layout this guide does not show (tabs, cards, KPIs):
   `seal_search` in `Reports\Samples` (e.g. `Tab Page`, `Card`, `KPI`, `Container`,
   `ShowTotal`), then `seal_read` the sample around the line. An access denied or a
   missing folder means this repository has no samples: do not retry, use the
   views below. `view_template_list` lists the views; `view_template_get_parameters` gives
   the parameters of a template; `seal_read` on `Views\<Template>.cshtml` shows how
   it renders them.
3. **Check the classes**: `seal_describe_class` (`ReportElement`,
   `ReportRestriction`, `ReportModel`, `ReportView`…) gives the valid XML elements,
   their enumeration values and defaults. An omitted element keeps its default:
   write only what differs. Skip this step for what the example and the rules below
   already show: a class description is long and is paid again at each next step.
4. **Write**: new report → `report_create_from_xml`; change to a saved report →
   `report_patch_xml` (XPath set/insert/remove; call `report_get_xml` first). A
   change of view parameters only can also use `style-report-view`.
   To only answer a question with figures (nothing to keep), use
   `report_execute_from_xml` instead: same XML, views optional, nothing saved.
   Save it later with `report_create_from_xml` if the user asks.
5. **Test and fix**: each save executes the report with its default criteria and
   renders its views. `TEST FAILED`, `VIEW RENDER FAILED` or a timeout → fix and save
   again before answering. `0 row(s)` → check the filter values, or tell the user
   nothing matches. A report that compares items must return all of them: `1 row(s)`
   on a comparison means a filter removed what is compared, fix it before answering
   (highlight the item, do not filter on it). Use `render_picture: true` once to check
   a layout (tabs, containers, charts) when the result is not obvious.
6. **Answer**: the report exists only after a successful save in this turn. Give the
   row count; explain any difference with a figure already given in the conversation
   (a report applies exactly the filters the user validated, never an extra one).
   Propose execution with the `[EXECUTE_REPORT:...]` tag, using the returned path.

## Structure

`Report` > `Sources/ReportSource` (MetaSourceGUID) > `Models/ReportModel`
(SourceGUID, Elements, Restrictions) > `Views/ReportView` tree:
`Report` view (root, = `<ViewGUID>` of the report) > `Model` view (`<ModelGUID>` =
the model; no data without it) > `Container` > result views (`Page Table`,
`Data Table`, `Chart JS`, `Map`…). Tabs, cards, KPIs, widgets: copy the tree of a
sample. A model is executed only if a view displays it.

Minimal list with one prompted restriction:

```xml
<?xml version="1.0"?>
<Report xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <GUID>a</GUID><ViewGUID>b</ViewGUID><DisplayName>Orders of France</DisplayName>
  <Sources><ReportSource><GUID>c</GUID><Name>Northwind</Name><ConnectionGUID>1</ConnectionGUID>
    <MetaSourceGUID>«datasource_list GUID»</MetaSourceGUID></ReportSource></Sources>
  <Models><ReportModel><GUID>d</GUID><Name>Orders</Name><SourceGUID>c</SourceGUID>
    <Elements>
      <ReportElement><GUID>e1</GUID><Name>Orders.OrderDate</Name><PivotPosition>Row</PivotPosition><MetaColumnGUID>«column GUID»</MetaColumnGUID></ReportElement>
      <ReportElement><GUID>e2</GUID><Name>Orders.Freight</Name><PivotPosition>Data</PivotPosition><AggregateFunction>Sum</AggregateFunction><ShowTotal>Column</ShowTotal><MetaColumnGUID>«column GUID»</MetaColumnGUID></ReportElement>
    </Elements>
    <Restriction>[f1]</Restriction>
    <Restrictions><ReportRestriction><GUID>f1</GUID><Name>Orders.ShipCountry</Name><MetaColumnGUID>«column GUID»</MetaColumnGUID>
      <Prompt>Prompt</Prompt><Operator>Contains</Operator><Value1>France</Value1></ReportRestriction></Restrictions>
  </ReportModel></Models>
  <Views><ReportView><GUID>b</GUID><Name>View</Name><TemplateName>Report</TemplateName><Views>
    <ReportView><GUID>h</GUID><Name>Orders</Name><TemplateName>Model</TemplateName><ModelGUID>d</ModelGUID><Views>
      <ReportView><GUID>i</GUID><Name>Container</Name><TemplateName>Container</TemplateName><Views>
        <ReportView><GUID>j1</GUID><Name>Page Table</Name><TemplateName>Page Table</TemplateName><SortOrder>1</SortOrder></ReportView>
        <ReportView><GUID>j2</GUID><Name>Data Table</Name><TemplateName>Data Table</TemplateName><SortOrder>2</SortOrder></ReportView>
      </Views></ReportView></Views></ReportView></Views></ReportView></Views>
</Report>
```

Other restriction types, in the same `<Restrictions>` (each key in `<Restriction>`,
e.g. `<Restriction>[f1] AND [f2] AND [f3]</Restriction>`):

```xml
<ReportRestriction><GUID>f2</GUID><Name>Orders.ShipCountry</Name><MetaColumnGUID>«column GUID»</MetaColumnGUID>
  <Prompt>Prompt</Prompt><Operator>Equal</Operator><EnumValues><string>Germany</string></EnumValues></ReportRestriction>
<ReportRestriction><GUID>f3</GUID><Name>Orders.Freight</Name><MetaColumnGUID>«column GUID»</MetaColumnGUID>
  <Prompt>Prompt</Prompt><Operator>GreaterEqual</Operator><Value1>10</Value1></ReportRestriction>
```

Enumerated column → `Equal` + `<EnumValues>` (the id of the list), never `<Value1>`;
number → `Greater`, `GreaterEqual`, `Smaller`, `SmallerEqual`, `Between` with
`<Value1>`/`<Value2>`; date or year → `<Date1>`/`<Date2>` (`2024-01-01`).
Several values of a text column (e.g. two or three city names to compare) → ONE
restriction, `Equal`, one value per `<Value1>` to `<Value4>` (4 values at most), never
one restriction per value joined by AND (no row) and never `Contains` with a list:

```xml
<ReportRestriction><GUID>f4</GUID><Name>Customers.City</Name><MetaColumnGUID>«column GUID»</MetaColumnGUID>
  <Prompt>Prompt</Prompt><Operator>Equal</Operator><Value1>Berlin</Value1><Value2>London</Value2></ReportRestriction>
```

## GUID rules

- `<MetaSourceGUID>` from `datasource_list`, every `<MetaColumnGUID>` and
  `<JoinGUID>` from `datasource_get_detail`: copied verbatim, **never invented or
  sequenced**.
- Internal GUIDs (`GUID`, `ViewGUID`, `SourceGUID`, `ModelGUID`, `[key]` in
  `<Restriction>`, `EnumGUIDRE`): short placeholders (`a`, `d`, `f1`) kept consistent
  in a new report, regenerated by the tool. In a patch keep the real GUIDs and use
  placeholders only for the new elements. Never mix real GUIDs and placeholders for
  the same object.
- Paths: `Reports\Folder\report_name.srex` or `Personal\report_name.srex`.
  `overwrite: true` only to replace a report the user asked to replace.

## Rules the tools do not check

- **Names**: friendly display names ("Sales of 1997 per Category"); file names in
  lowercase with underscores. `<Name>` of an element = name of its column
  (`Table.Column`). A `<DisplayName>` on each measure avoids generated labels such as
  "Maximum of …" and a second save.
- **Elements**: `PivotPosition` Row (dimension), Column (cross-tab axis), Data
  (measure, with `AggregateFunction`: `Sum`, `Min`, `Max`, `Avg`, `Count` or
  `CountDistinct`), Page only if asked. A cross-tab (Row + Column)
  sets `<ShowFirstLine>false</ShowFirstLine>` on the model.
- **Formats**: `<Format>` of the `ReportElement`, a .NET format: `N1` or `N2` for a
  rate, ratio or average (the default hides the decimals), `N4` for a latitude or
  longitude, `0` for a year. Seal adds the standard format `Custom` it needs. After a
  change of format, check the values returned by the test execution.
- **Totals**: every Data element has `<ShowTotal>`: `Column` for a flat table,
  `RowColumn` for a cross-tab. Sorting on the total column:
  `data_tables_sort_configuration` = `[{LAST},'desc']` on the Data Table view.
  In a list (no Data element, one row per item), an additive numeric Row
  element (count, amount, population) can also get `<ShowTotal>Column</ShowTotal>`:
  its values are summed in the total row. Never on a ratio, a percentage, an
  average or a value repeated on several rows.
- **Sort**: no `<SortOrder>` unless asked. Top N → measure `1 Descendant`, every Page, Row and Column element
  `<SortOrder>Not sorted</SortOrder>` (they are sorted before the Data elements:
  otherwise the limit keeps the first labels in alphabetical order), a smaller
  `MaxNumberOfRecords`, plus `data_warning_show` = `false` on the Data Table view.
  Check that the first row has the largest value. A sort for the chart only uses `SerieSortType`/`SerieSortOrder`.
- **Restrictions**: every requested filter is prompted (`Prompt`, `PromptTwoValues`
  for a date range) and pre-filled with the requested value; `None` only for a
  fixed filter the user asked for. `<Prompt>` holds one of these types, never a
  label: the label goes in `<DisplayName>`. `Required` stays false unless the value is
  mandatory. Text → `Contains`; enumerated column (marked `enumerated list` by
  `datasource_get_detail`, never judged by its name) → `Equal`/`NotEqual` with
  `<EnumValues><string>id</string></EnumValues>`; empty/null → `IsEmpty`,
  `IsNotEmpty`, `IsNull`, `IsNotNull` with no value. A concrete year or date →
  literal `<Date1>`/`<Date2>`, never a keyword; keywords (`ThisYear`,
  `Today-1D`…) only for relative periods. More than 4 prompted restrictions →
  `restrictions_per_row` = 6 on the root Report view.
- **Drop-down list** on a column without enumerated list: define a `<MetaEnum>` in
  `<ReportSource><MetaData><Enums>` and reference it with `<EnumGUIDRE>` on the
  restriction (`Equal`/`NotEqual`). For the values of a column, give
  `<MetaEnum><GUID>en1</GUID><Name>Cities</Name><FromColumnGUID>«column GUID»</FromColumnGUID></MetaEnum>`:
  the tool generates the list SQL, allowed at every level. A `<Sql>` you write yourself
  requires the Sql level; a fixed list uses `<Values><MetaEV><Id>A</Id><Val>Active</Val></MetaEV></Values>`
  (the only choice on a NoSQL source). Never modify the data source for one report.
- **View parameters rendered as code** (colors, CSS, summaries…) accept below the
  Scripts level: colors as `['#1f77b4','green','rgba(0,0,0,0.5)']`, color mappings as
  `'ok':'green','ko':'#ff0000'`, CSS declarations `property: value;` (no `url(`), class
  names, HTML without script or event handler (also the text of a Free view), gauge zones
  `[0.3,'#30B32D'],[1,'red']`. A parameter marked "not a free text" by
  `view_template_get_parameters` only accepts a plain value; titles and column names
  accept any text. A parameter unknown in the template is refused.
  `<ContainsHtml>` and the advanced options (`gauge_options`, `map_options`) other than
  plain `name:value` pairs require the Scripts level.
- **Outer joins** for one report ("even those without orders"): `<JoinOverrides>`
  with `LeftOuter`/`RightOuter` (Left/Right as listed by `datasource_get_detail`); a
  filter on the optional table goes in `<AdditionalClause>`, not in a restriction.
- **Charts** (Chart JS by default): Row dimension `<SerieDefinition>Axis</SerieDefinition>`,
  each Data measure drawn `<ChartJSSerie>Bar</ChartJSSerie>` (Line for a trend, Pie
  for a part-of-whole; a measure not drawn has no serie), optional Column element
  `<SerieDefinition>Splitter</SerieDefinition>` for several series (needed to stack),
  and a `Chart JS` view in the Container. `<SerieDefinition>` goes only on a Row or
  Column element, never on a Data element (ignored). Without the Axis only the first
  row is drawn. Each chart view reads the serie of its own
  engine: `Chart Echarts` → `<EChartsSerie>`, `Chart Plotly` → `<PlotlySerie>`,
  `Chart Scottplot` → `<ScottPlotSerie>` (e.g. `<EChartsSerie>Pie</EChartsSerie>`).
  Set the serie of every engine displayed for the model, otherwise its view is empty.
- **Two Y axes**: measures of different scales or units in one chart (a count or a
  population with percentages) → `<YAxisType>Secondary</YAxisType>` on the Data
  element(s) of the second axis, the others stay on the primary axis; axis titles
  `chartjs_yaxis_title` / `chartjs_yaxis2_title` (`echarts_yaxis2_title`,
  `plotly_yaxis2_title`). A title alone creates no axis. Bars on one axis and a
  `Line` on the other read best.
- **Maps**: only if the source has latitude/longitude columns (as Row elements, no
  aggregation) and a `Map` view in the Container (`map_label`, `map_color_column`,
  `map_size_column`; `map_latitude`/`map_longitude` when the column names do not
  contain latitude/longitude). Without coordinates, say a map is not possible.
- **Order in a Container**: a chart or a map comes first, the tables after it
  (`<SortOrder>` 1 for the chart or map, then 2, 3 for the tables). When you add a
  chart or a map to an existing report, give it the lowest `<SortOrder>` and renumber
  the tables after it: never append it below the tables.
- **Status colors**: when a chart or a map shows a status, a level or a rating (OK/KO,
  Good/Average/Poor, Excellent/Insufficient, Error…), color each value by its meaning
  unless the user chose other colors: positive → green `#2ca02c`, intermediate or
  warning → orange `#ff7f0e`, negative or error → red `#d62728`, unknown or not
  applicable → grey `#7f7f7f`. Map every value (labels exactly as displayed: case,
  accents, spaces; read them in the test rows or with `database_get_sample_values`)
  with `chartjs_color_mappings` / `plotly_color_mappings`
  (`'Good':'#2ca02c','Average':'#ff7f0e','Poor':'#d62728'`) or `map_colors` (one
  `value=color` per line). Chart JS maps the axis labels of a pie but the series of a
  bar or a line: for bars per status, put the status in a Column element with
  `<SerieDefinition>Splitter</SerieDefinition>`. `Chart Echarts` and `Chart Scottplot`
  have no mapping usable here: use `Chart JS` for a status chart.
- **Record limit**: models are limited to 5000 records by default; pass
  `no_record_limit: true` only if the user asks. When the test says the limit is
  reached, tell the user and offer, in the same answer, to show all the rows (with
  the real count when you know it, e.g. a follow-up « Show all the 14,257 assets »),
  above all for a map, a chart or a total built on detail rows: a partial result
  gives a wrong picture. Above about 50,000 rows, offer a filter (criterion, area)
  or a grouping instead. Never remove the limit without the user's agreement.
- **Editable criteria** on an existing report: set `Prompt` and keep the current
  values as defaults.
- **Only describe what is saved.** If part of the request cannot be done, say so.
- Only use the sources and folders the user can access; never emit a parameter whose
  value equals its default.
