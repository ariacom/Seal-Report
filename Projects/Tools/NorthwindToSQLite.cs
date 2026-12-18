#:package Microsoft.Data.SqlClient@7.1.0
#:package System.Data.SQLite.Core@1.0.119
#:package System.Security.Cryptography.Pkcs@10.0.13

// Generates Repository/Databases/Northwind.sqlite, the sample database delivered with Seal Report, from a SQL Server Northwind database.
// .NET 10 file-based app, run from this folder:
//   dotnet run NorthwindToSQLite.cs -- "<SQL Server connection string>" "..\..\Repository\Databases\Northwind.sqlite"
// Dates are written as text 'yyyy-MM-dd HH:mm:ss' (the format of Seal restrictions), money/real as REAL,
// ntext/nvarchar as TEXT, image as BLOB. Table and column names are kept as is ("Order Details").
using System.Data.SQLite;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

var sqlCs = args.Length > 0 ? args[0] : "Server=localhost;Database=Northwind;Trusted_Connection=True;TrustServerCertificate=True;";
var output = args.Length > 1 ? args[1] : "Northwind.sqlite";

string[] tables = ["Categories", "CustomerDemographics", "Customers", "CustomerCustomerDemo", "Employees", "EmployeeTerritories",
    "Region", "Territories", "Shippers", "Suppliers", "Products", "Orders", "Order Details"];

if (File.Exists(output)) File.Delete(output);
using var sql = new SqlConnection(sqlCs);
sql.Open();
using var lite = new SQLiteConnection($"Data Source={output};");
lite.Open();

string Q(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

string LiteType(string sqlType) => sqlType switch
{
    "int" or "smallint" or "tinyint" or "bigint" or "bit" => "INTEGER",
    "money" or "smallmoney" or "decimal" or "numeric" or "real" or "float" => "REAL",
    "datetime" or "smalldatetime" or "datetime2" or "date" => "DATETIME",
    "image" or "varbinary" or "binary" => "BLOB",
    _ => "TEXT"
};

List<(string Table, string Column, string Ref, string RefColumn)> foreignKeys = [];
using (var cmd = new SqlCommand(@"SELECT tp.name, cp.name, tr.name, cr.name FROM sys.foreign_key_columns fkc
JOIN sys.tables tp ON tp.object_id=fkc.parent_object_id JOIN sys.columns cp ON cp.object_id=fkc.parent_object_id AND cp.column_id=fkc.parent_column_id
JOIN sys.tables tr ON tr.object_id=fkc.referenced_object_id JOIN sys.columns cr ON cr.object_id=fkc.referenced_object_id AND cr.column_id=fkc.referenced_column_id", sql))
using (var r = cmd.ExecuteReader()) while (r.Read()) foreignKeys.Add((r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)));

var total = 0;
foreach (var table in tables)
{
    var columns = new List<(string Name, string Type, bool Nullable)>();
    using (var cmd = new SqlCommand("SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME=@t ORDER BY ORDINAL_POSITION", sql))
    {
        cmd.Parameters.AddWithValue("@t", table);
        using var r = cmd.ExecuteReader();
        while (r.Read()) columns.Add((r.GetString(0), r.GetString(1), r.GetString(2) == "YES"));
    }
    var pk = new List<string>();
    using (var cmd = new SqlCommand(@"SELECT c.name FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.is_primary_key=1 AND i.object_id=OBJECT_ID(@t) ORDER BY ic.key_ordinal", sql))
    {
        cmd.Parameters.AddWithValue("@t", "[" + table + "]");
        using var r = cmd.ExecuteReader();
        while (r.Read()) pk.Add(r.GetString(0));
    }

    var ddl = new StringBuilder($"CREATE TABLE {Q(table)} (");
    ddl.Append(string.Join(", ", columns.Select(c => $"{Q(c.Name)} {LiteType(c.Type)}{(c.Nullable ? "" : " NOT NULL")}")));
    if (pk.Count > 0) ddl.Append($", PRIMARY KEY ({string.Join(", ", pk.Select(Q))})");
    foreach (var fk in foreignKeys.Where(f => f.Table == table && tables.Contains(f.Ref)))
        ddl.Append($", FOREIGN KEY ({Q(fk.Column)}) REFERENCES {Q(fk.Ref)} ({Q(fk.RefColumn)})");
    ddl.Append(')');
    using (var cmd = new SQLiteCommand(ddl.ToString(), lite)) cmd.ExecuteNonQuery();

    using var tx = lite.BeginTransaction();
    var insert = new SQLiteCommand($"INSERT INTO {Q(table)} VALUES ({string.Join(", ", columns.Select((c, i) => "@p" + i))})", lite, tx);
    for (int i = 0; i < columns.Count; i++) insert.Parameters.Add(new SQLiteParameter("@p" + i));
    var rows = 0;
    using (var cmd = new SqlCommand($"SELECT * FROM [{table}]", sql))
    using (var r = cmd.ExecuteReader())
    {
        while (r.Read())
        {
            for (int i = 0; i < columns.Count; i++)
            {
                object v = r.GetValue(i);
                if (v is DateTime d) v = d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                else if (v is float f) v = (double)(decimal)f;          // real 0.15f -> 0.15, not 0.150000006
                else if (v is decimal m) v = (double)m;
                else if (v is bool b) v = b ? 1 : 0;
                else if (v is short s) v = (long)s;
                else if (v is byte by) v = (long)by;
                insert.Parameters[i].Value = v;
            }
            insert.ExecuteNonQuery();
            rows++;
        }
    }
    tx.Commit();
    foreach (var fk in foreignKeys.Where(f => f.Table == table && tables.Contains(f.Ref)))
        using (var cmd = new SQLiteCommand($"CREATE INDEX {Q("IX_" + table.Replace(" ", "") + "_" + fk.Column)} ON {Q(table)} ({Q(fk.Column)})", lite)) cmd.ExecuteNonQuery();
    Console.WriteLine($"{table}: {rows} rows");
    total += rows;
}
using (var cmd = new SQLiteCommand("VACUUM", lite)) cmd.ExecuteNonQuery();
Console.WriteLine($"Total {total} rows -> {Path.GetFullPath(output)} ({new FileInfo(output).Length / 1024} KB)");
