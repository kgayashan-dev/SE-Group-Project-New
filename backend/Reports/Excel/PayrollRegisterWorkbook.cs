using backend.Reports.Models;
using ClosedXML.Excel;

namespace backend.Reports.Excel;

// Defines the payroll register workbook behavior and data used by this feature.
public class PayrollRegisterWorkbook
{
    private readonly PayrollRegisterReportModel _model;

    public PayrollRegisterWorkbook(PayrollRegisterReportModel model)
    {
        _model = model;
    }

    // Builds the output for generate from the supplied data.
    public byte[] Generate()
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Payroll Register");

        // 1. Title Block
        ws.Cell(1, 1).Value = _model.Metadata.CompanyName;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromArgb(30, 58, 138);

        ws.Cell(2, 1).Value = "PAYROLL REGISTER REPORT";
        ws.Cell(2, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Style.Font.FontSize = 11;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromArgb(15, 23, 42);

        var periodSummary = $"Period: {_model.Metadata.PeriodName} ({_model.Metadata.PeriodCode}) | " +
                            $"Dates: {_model.Metadata.StartDate:dd-MMM-yyyy} to {_model.Metadata.EndDate:dd-MMM-yyyy} | " +
                            $"Exported: {_model.Metadata.GeneratedDate:dd-MMM-yyyy HH:mm} by {_model.Metadata.GeneratedBy}";
        ws.Cell(3, 1).Value = periodSummary;
        ws.Cell(3, 1).Style.Font.FontSize = 9;
        ws.Cell(3, 1).Style.Font.FontColor = XLColor.FromArgb(100, 116, 139);

        // 2. Table Headers (Row 5)
        int headerRow = 5;
        string[] headers =
        {
            "#", "Emp No", "Employee Name", "NIC", "Department", "Designation",
            "Bank Name", "Account No", "Sched Days", "Worked Days", "Leave Days",
            "OT (Mins)", "OT Amount", "Basic Salary", "Allowances", "Gross Salary",
            "Emp Deductions", "Total Deductions", "Net Salary", "Employer Contrib",
            "Employer Total Cost", "Payslip No", "Status"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(headerRow, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 9;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 41, 59); // Slate-800
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.Horizontal = i >= 8 && i <= 20
                ? XLAlignmentHorizontalValues.Right
                : XLAlignmentHorizontalValues.Left;
        }

        // 3. Populate Rows
        int currentRow = headerRow + 1;
        int seq = 1;

        foreach (var row in _model.Rows)
        {
            ws.Cell(currentRow, 1).Value = seq++;
            ws.Cell(currentRow, 2).Value = row.EmployeeNumber;
            ws.Cell(currentRow, 3).Value = row.EmployeeName;
            ws.Cell(currentRow, 4).Value = row.NIC ?? "-";
            ws.Cell(currentRow, 5).Value = row.DepartmentName;
            ws.Cell(currentRow, 6).Value = row.DesignationName;
            ws.Cell(currentRow, 7).Value = row.BankName ?? "-";
            ws.Cell(currentRow, 8).Value = row.BankAccountNumber ?? "-";

            ws.Cell(currentRow, 9).Value = (double)row.ScheduledWorkingDays;
            ws.Cell(currentRow, 9).Style.NumberFormat.Format = "#,##0.##";

            ws.Cell(currentRow, 10).Value = (double)row.WorkedDays;
            ws.Cell(currentRow, 10).Style.NumberFormat.Format = "#,##0.##";

            ws.Cell(currentRow, 11).Value = (double)(row.PaidLeaveDays + row.UnpaidLeaveDays);
            ws.Cell(currentRow, 11).Style.NumberFormat.Format = "#,##0.##";

            ws.Cell(currentRow, 12).Value = row.OvertimeMinutes;
            ws.Cell(currentRow, 12).Style.NumberFormat.Format = "#,##0";

            ws.Cell(currentRow, 13).Value = (double)row.OvertimeAmount;
            ws.Cell(currentRow, 13).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 14).Value = (double)row.BasicSalary;
            ws.Cell(currentRow, 14).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 15).Value = (double)row.AllowanceTotal;
            ws.Cell(currentRow, 15).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 16).Value = (double)row.GrossSalary;
            ws.Cell(currentRow, 16).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 17).Value = (double)row.EmployeeContributionTotal;
            ws.Cell(currentRow, 17).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 18).Value = (double)row.DeductionTotal;
            ws.Cell(currentRow, 18).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 19).Value = (double)row.NetSalary;
            ws.Cell(currentRow, 19).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 20).Value = (double)row.EmployerContributionTotal;
            ws.Cell(currentRow, 20).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 21).Value = (double)row.EmployerPayrollCost;
            ws.Cell(currentRow, 21).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(currentRow, 22).Value = row.PayslipNumber;
            ws.Cell(currentRow, 23).Value = "FINALIZED";

            // Subtle row stripes
            if (seq % 2 == 0)
            {
                var rowRange = ws.Range(currentRow, 1, currentRow, headers.Length);
                rowRange.Style.Fill.BackgroundColor = XLColor.FromArgb(248, 250, 252);
            }

            // Cell borders
            var borderRange = ws.Range(currentRow, 1, currentRow, headers.Length);
            borderRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            borderRange.Style.Border.BottomBorderColor = XLColor.FromArgb(226, 232, 240);

            currentRow++;
        }

        // 4. Totals Row
        int totalRow = currentRow;
        ws.Cell(totalRow, 1).Value = "TOTALS";
        ws.Cell(totalRow, 1).Style.Font.Bold = true;
        ws.Range(totalRow, 1, totalRow, 8).Merge();
        ws.Range(totalRow, 1, totalRow, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        if (_model.Rows.Count > 0)
        {
            int startR = headerRow + 1;
            int endR = totalRow - 1;

            // Numeric totals using formulas
            ws.Cell(totalRow, 9).FormulaA1 = $"SUM(I{startR}:I{endR})";
            ws.Cell(totalRow, 9).Style.NumberFormat.Format = "#,##0.##";

            ws.Cell(totalRow, 10).FormulaA1 = $"SUM(J{startR}:J{endR})";
            ws.Cell(totalRow, 10).Style.NumberFormat.Format = "#,##0.##";

            ws.Cell(totalRow, 11).FormulaA1 = $"SUM(K{startR}:K{endR})";
            ws.Cell(totalRow, 11).Style.NumberFormat.Format = "#,##0.##";

            ws.Cell(totalRow, 12).FormulaA1 = $"SUM(L{startR}:L{endR})";
            ws.Cell(totalRow, 12).Style.NumberFormat.Format = "#,##0";

            ws.Cell(totalRow, 13).FormulaA1 = $"SUM(M{startR}:M{endR})";
            ws.Cell(totalRow, 13).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 14).FormulaA1 = $"SUM(N{startR}:N{endR})";
            ws.Cell(totalRow, 14).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 15).FormulaA1 = $"SUM(O{startR}:O{endR})";
            ws.Cell(totalRow, 15).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 16).FormulaA1 = $"SUM(P{startR}:P{endR})";
            ws.Cell(totalRow, 16).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 17).FormulaA1 = $"SUM(Q{startR}:Q{endR})";
            ws.Cell(totalRow, 17).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 18).FormulaA1 = $"SUM(R{startR}:R{endR})";
            ws.Cell(totalRow, 18).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 19).FormulaA1 = $"SUM(S{startR}:S{endR})";
            ws.Cell(totalRow, 19).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 20).FormulaA1 = $"SUM(T{startR}:T{endR})";
            ws.Cell(totalRow, 20).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(totalRow, 21).FormulaA1 = $"SUM(U{startR}:U{endR})";
            ws.Cell(totalRow, 21).Style.NumberFormat.Format = "#,##0.00";
        }

        var totalRange = ws.Range(totalRow, 1, totalRow, headers.Length);
        totalRange.Style.Font.Bold = true;
        totalRange.Style.Fill.BackgroundColor = XLColor.FromArgb(241, 245, 249);
        totalRange.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        totalRange.Style.Border.BottomBorder = XLBorderStyleValues.Double;

        // Auto-fit columns with safety bounds
        ws.Columns(1, headers.Length).AdjustToContents(10.0, 45.0);

        // Freeze headers
        ws.SheetView.FreezeRows(headerRow);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }
}
