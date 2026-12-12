using System.Data;
using System.Data.SqlClient;

namespace backend.HelperClasses;

// Defines the dbaccess behavior and data used by this feature.
public class DBAccess
{
    private readonly string _connectionString;

    public DBAccess(IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connStr) || connStr.Contains("YOUR_DATABASE_PASSWORD_HERE", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Database connection string is not configured. Set 'ConnectionStrings:DefaultConnection' via environment variable or user secrets.");
        }
        _connectionString = connStr;
    }

    // Returns the result produced by get data.
    public DataTable GetData(string storedProcName, SqlParameter[]? parameters = null)
    {
        using var con = new SqlConnection(_connectionString);
        using var cmd = new SqlCommand(storedProcName, con);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandTimeout = 1000;

        if (parameters != null)
            cmd.Parameters.AddRange(parameters);

        var resultTable = new DataTable();
        con.Open();

        using var reader = cmd.ExecuteReader();
        resultTable.Load(reader);

        while (!reader.IsClosed && reader.NextResult())
            while (reader.Read()) { /* consume */ }

        return resultTable;
    }

    // Returns the result produced by get data by query.
    public DataTable GetDataByQuery(string query, SqlParameter[]? parameters = null)
    {
        using var con = new SqlConnection(_connectionString);
        using var cmd = new SqlCommand(query, con);
        cmd.CommandType = CommandType.Text;
        cmd.CommandTimeout = 1000;

        if (parameters != null)
            cmd.Parameters.AddRange(parameters);

        var resultTable = new DataTable();
        con.Open();

        using var reader = cmd.ExecuteReader();
        resultTable.Load(reader);

        return resultTable;
    }

    // Handles the command workflow.
    public async Task ExecuteCommandAsync(string storedProcName, SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(_connectionString);
        await using var command = new SqlCommand(storedProcName, connection);
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = 1000;
        command.Parameters.AddRange(parameters);
        await connection.OpenAsync();
        await command.ExecuteNonQueryAsync();
    }

    // Returns the result produced by get data set.
    public DataSet GetDataSet(string storedProcName, SqlParameter[]? parameters = null)
    {
        using var con = new SqlConnection(_connectionString);
        using var cmd = new SqlCommand(storedProcName, con);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandTimeout = 1000;

        if (parameters != null)
            cmd.Parameters.AddRange(parameters);

        using var da = new SqlDataAdapter(cmd);
        var ds = new DataSet();
        da.Fill(ds);
        return ds;
    }

    // Handles the command workflow.
    public void ExecuteCommand(string storedProcName, SqlParameter[] parameters)
    {
        using var connection = new SqlConnection(_connectionString);
        using var command = new SqlCommand(storedProcName, connection);
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.AddRange(parameters);
        connection.Open();
        command.ExecuteNonQuery();
    }
}
