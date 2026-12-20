# Build a report from SQL

Use this skill when the user asks to create a new report backed by a SQL query
(a "report from SQL", "a report on the X table", "show me a report of …").
Follow these steps in order — do not skip the exploration steps.

## 1. Pick the data source

- Call `datasource_list` first to see the available sources, their connections,
  and tables, with the GUIDs you must pass to the other tools.
- If the user named a source, use its GUID. Otherwise use the default source
  (omit `datasource_guid`) unless the request clearly points to another one.

## 2. Understand the schema before writing SQL

- Call `datasource_get_detail` (or `database_get_columns`) to confirm the exact
  table and column names and their types. Never guess column names.
- When the request involves filtering on a category/enum column, call
  `database_get_sample_values` to discover the real values to filter on.

## 3. Write and validate the SQL

- Write a single `SELECT` statement. Keep it portable to the source's database
  engine; use the column names exactly as returned in step 2.
- Validate it with `database_execute_query` before creating the report. If it
  errors or returns unexpected rows, fix the SQL and re-run until it is correct.
- Prefer explicit column lists over `SELECT *` so the report columns are stable.
- Never run INSERT, UPDATE, DELETE, or DDL via `database_execute_query`.

### SQL dialect (use `DatabaseType` from `datasource_get_detail`)
- **MSSQLServer** → `[square bracket]` quoting, `TOP N`, `GETDATE()`
- **MySQL** → `` `backtick` `` quoting, `LIMIT N`, `NOW()`
- **PostgreSQL** → `"double quote"` quoting, `LIMIT N`, `NOW()`
- **Oracle** → `"double quote"` quoting, `ROWNUM`, `SYSDATE`
- **SQLite** → `"double quote"` quoting for names with spaces (e.g. `"Order Details"`), `LIMIT N`, `datetime('now')`,
  `||` to concatenate (never `+`). Dates are stored as text `yyyy-MM-dd HH:mm:ss`: no `YEAR()`, `MONTH()`,
  `DATEPART()` or `DATEADD()`; use `strftime('%Y', col)`, `strftime('%m', col)`, `date(col, 'start of month')`,
  `date(col, '+1 month')`, and compare with text literals (`col >= '1997-01-01'`). Cast a year or month to a number
  with `CAST(strftime('%Y', col) AS INTEGER)`.

### Hard rules for the report SQL
- **Never put `ORDER BY` in the SQL source** — Seal Report sorts at the view
  level; an `ORDER BY` in the source SQL breaks subqueries and CTEs.
  **Exception — top-N queries:** when the SQL keeps only the first N rows (`TOP N`, `LIMIT N`,
  `FETCH FIRST N ROWS`), the `ORDER BY` defines **which** rows are kept and is **mandatory**
  (e.g. `SELECT TOP 5 … GROUP BY … ORDER BY SUM(…) DESC`). Without it the database returns
  N arbitrary rows. An `ORDER BY` combined with a row limit is valid inside the runtime subquery.
- **Never end the SQL with a semicolon** — the query is wrapped inside a
  `FROM (…) AS sub` at runtime; a trailing `;` causes a syntax error.
- **Computed column aliases must use CamelCase** — write `SUM(x) AS TotalSales`,
  never `SUM(x) AS [Total Sales]` or `SUM(x) AS "Total Sales"`. Square brackets
  and quoted identifiers are only for referencing existing table/column names
  that require quoting.

## 4. Create the report

- Call `report_create_from_sql` with the validated `sql`, a clear `display_name`,
  the chosen `source_guid`, and a destination `path`.
- **Always give `columns`**: for every column of the `SELECT`, a readable `title` in the user's language, with the unit
  (`{"name": "MedianIncome", "title": "Median income (€)", "format": "N0"}`). The SQL aliases are never a title: several
  databases return them in lower case (`medianincome`). A number is shown **without decimals by default**: give a
  `format` to every rate, ratio, average or score (`N1`, `N2`), latitude or longitude (`N4`), and `0` to a year.
- If the user did not specify a folder, ask or use the current working folder.
- **The report exists only once `report_create_from_sql` has returned success in the current turn.**
  Never tell the user a report was created or saved, and never give a path, before that:
  validating the SQL creates nothing. If the call returns an error, fix it and call again, or report the error.
- **Read the test execution** appended to the success message (the tool runs the saved report): `TEST FAILED` or a
  timeout → fix the SQL and call again with `overwrite: true` before answering; a warning on the titles or the formats →
  call again with `overwrite: true` and the corrected `columns` before answering; `0 row(s)` → check the filter values,
  or tell the user that nothing matches. If the row count differs from a figure already given in the conversation,
  explain the difference before concluding.
- Report back the created report path (exactly as returned by the tool), the row count of the test and a one-line
  summary of what it contains.
- The result is limited to **5000 records** by default: tell the user. Pass `no_record_limit: true` only when the user
  asks for no limit. When the test says the limit is reached, offer in the same answer to show all the rows (with the
  real count when you know it), above all for a map, a chart or a total built on detail rows; above about 50,000 rows,
  offer a filter or a grouping instead. Never remove the limit without the user's agreement.

## Notes

- This is for SQL-model reports. If the request is better served by the source's
  defined metadata columns (tabular/pivot on the model), that is a metadata
  report instead — say so rather than forcing SQL.
- Respect the user's access rights: only use sources and folders they can access.
