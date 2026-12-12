using backend.HelperClasses;
using backend.Reports.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace backend.Reports.Pdf;

// Defines the employee payslip document behavior and data used by this feature.
public class EmployeePayslipDocument : IDocument
{
    private readonly PayslipReportModel _model;

    public EmployeePayslipDocument(PayslipReportModel model)
    {
        _model = model;
    }

    // Returns the result produced by get metadata.
    public DocumentMetadata GetMetadata() => new()
    {
        Title = $"Payslip - {_model.PeriodCode} - {_model.EmployeeNumber}",
        Author = _model.CompanyName,
        Subject = $"Official Payslip for {_model.EmployeeName} ({_model.EmployeeNumber}) - Period {_model.PeriodCode}",
        CreationDate = DateTime.Now
    };

    // Returns the result produced by get settings.
    public DocumentSettings GetSettings() => DocumentSettings.Default;

    // Builds the output for compose from the supplied data.
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(1.2f, Unit.Centimetre);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato").FontColor(Colors.Grey.Darken4));

            page.Header().Element(ComposeHeader);
            page.Content().Element(ComposeContent);
            page.Footer().Element(ComposeFooter);
        });
    }

    // Builds the output for compose header from the supplied data.
    private void ComposeHeader(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                // Left: Company Info
                row.RelativeItem(7).Column(c =>
                {
                    c.Item().Text(_model.CompanyName).FontSize(13).Bold().FontColor(Colors.Blue.Darken4);
                    c.Item().Text(_model.CompanyAddress).FontSize(8).FontColor(Colors.Grey.Darken2);
                    c.Item().Text($"Tel: {_model.CompanyPhone}  |  Email: {_model.CompanyEmail}").FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                    if (!string.IsNullOrWhiteSpace(_model.CompanyRegistrationNumber))
                    {
                        c.Item().Text($"Company Reg No: {_model.CompanyRegistrationNumber}").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                    }
                });

                // Right: Payslip Badge & Period
                row.RelativeItem(5).AlignRight().Column(c =>
                {
                    c.Item().Background(Colors.Blue.Darken3).PaddingVertical(4).PaddingHorizontal(10)
                        .Text("PAYSLIP / SALARY SLIP").FontSize(10).Bold().FontColor(Colors.White);
                    c.Item().PaddingTop(3).Text($"Payslip No: {_model.PayslipNumber}").FontSize(8.5f).Bold();
                    c.Item().Text($"Period: {_model.PeriodName} ({_model.PeriodCode})").FontSize(8);
                    c.Item().Text($"Dates: {_model.StartDate:dd-MMM-yyyy} to {_model.EndDate:dd-MMM-yyyy}").FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                    if (_model.PaymentDate.HasValue)
                    {
                        c.Item().Text($"Pay Date: {_model.PaymentDate.Value:dd-MMM-yyyy}").FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                    }
                });
            });

            col.Item().PaddingVertical(6).LineHorizontal(1f).LineColor(Colors.Blue.Darken4);
        });
    }

    // Builds the output for compose content from the supplied data.
    private void ComposeContent(IContainer container)
    {
        container.Column(col =>
        {
            col.Spacing(7);

            // 1. Employee Info Card (2-column key-value grid)
            col.Item().Element(ComposeEmployeeDetails);

            // 2. Attendance & Work Days Strip
            col.Item().Element(ComposeAttendanceStrip);

            // 3. Earnings & Deductions Tables (Side by Side or Structured)
            col.Item().Element(ComposeLineItemsSection);

            // 4. Net Salary Card & In Words
            col.Item().Element(ComposeNetSalaryCard);

            // 5. Employer Contributions (Informational Section)
            col.Item().Element(ComposeEmployerContributions);
        });
    }

    // Builds the output for compose employee details from the supplied data.
    private void ComposeEmployeeDetails(IContainer container)
    {
        container.Border(0.75f).BorderColor(Colors.Grey.Lighten1).Background(Colors.Grey.Lighten5).Padding(6).Column(col =>
        {
            col.Item().Row(row =>
            {
                // Left Column
                row.RelativeItem().Column(c =>
                {
                    DetailRow(c, "Employee Name", _model.EmployeeName, isBold: true);
                    DetailRow(c, "Employee Number", _model.EmployeeNumber);
                    DetailRow(c, "Department", _model.DepartmentName);
                    DetailRow(c, "Designation", _model.DesignationName);
                });

                // Right Column
                row.RelativeItem().Column(c =>
                {
                    DetailRow(c, "NIC", string.IsNullOrWhiteSpace(_model.NIC) ? "-" : _model.NIC);
                    DetailRow(c, "Bank Name", string.IsNullOrWhiteSpace(_model.BankName) ? "-" : _model.BankName);
                    DetailRow(c, "Account No", string.IsNullOrWhiteSpace(_model.BankAccountNumber) ? "-" : _model.BankAccountNumber);
                    DetailRow(c, "Bank Branch", string.IsNullOrWhiteSpace(_model.BankBranch) ? "-" : _model.BankBranch);
                });
            });
        });
    }

    // Performs detail row for this feature.
    private static void DetailRow(ColumnDescriptor col, string label, string value, bool isBold = false)
    {
        col.Item().PaddingVertical(1).Row(r =>
        {
            r.ConstantItem(85).Text(label).FontSize(8).FontColor(Colors.Grey.Darken2);
            r.ConstantItem(8).Text(":").FontSize(8).FontColor(Colors.Grey.Darken2);
            var valText = r.RelativeItem().Text(value).FontSize(8);
            if (isBold) valText.Bold();
        });
    }

    // Builds the output for compose attendance strip from the supplied data.
    private void ComposeAttendanceStrip(IContainer container)
    {
        var items = new (string Title, string Value)[]
        {
            ("Scheduled Days", NumberFormatHelper.FormatQuantity(_model.ScheduledWorkingDays)),
            ("Worked Days", NumberFormatHelper.FormatQuantity(_model.WorkedDays)),
            ("Paid Leave", NumberFormatHelper.FormatQuantity(_model.PaidLeaveDays)),
            ("Unpaid Leave", NumberFormatHelper.FormatQuantity(_model.UnpaidLeaveDays)),
            ("Absent Days", NumberFormatHelper.FormatQuantity(_model.AbsentDays)),
            ("Overtime", _model.OvertimeMinutes > 0
                ? $"{_model.OvertimeMinutes / 60}h {_model.OvertimeMinutes % 60}m"
                : "-")
        };

        container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Row(row =>
        {
            row.Spacing(4);
            foreach (var (title, value) in items)
            {
                row.RelativeItem().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten5).Padding(3).Column(c =>
                {
                    c.Item().AlignCenter().Text(title).FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                    c.Item().AlignCenter().Text(value).FontSize(8.5f).Bold();
                });
            }
        });
    }

    // Builds the output for compose line items section from the supplied data.
    private void ComposeLineItemsSection(IContainer container)
    {
        var earnings = _model.EarningsItems.ToList();
        var deductions = _model.DeductionItems.ToList();

        container.Row(row =>
        {
            row.Spacing(8);

            // Left: Earnings Table
            row.RelativeItem().Column(col =>
            {
                col.Item().Background(Colors.Grey.Lighten3).PaddingVertical(3).PaddingHorizontal(5)
                    .Text("EARNINGS & ALLOWANCES").FontSize(8.5f).Bold().FontColor(Colors.Blue.Darken4);

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(3);
                        cd.RelativeColumn(1.8f);
                    });

                    table.Header(h =>
                    {
                        h.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).Text("Description").FontSize(7.5f).Bold();
                        h.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).AlignRight().Text("Amount (LKR)").FontSize(7.5f).Bold();
                    });

                    // Basic Salary
                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).Text("Basic Salary").FontSize(8);
                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).AlignRight().Text(_model.BasicSalary.ToString("N2")).FontSize(8);

                    // Overtime Amount (if > 0 and not already in items)
                    if (_model.OvertimeAmount > 0 && !earnings.Any(e => e.ComponentCode.Contains("OT") || e.ComponentName.Contains("Overtime")))
                    {
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).Text("Overtime Pay").FontSize(8);
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).AlignRight().Text(_model.OvertimeAmount.ToString("N2")).FontSize(8);
                    }

                    // Itemized Earnings
                    foreach (var item in earnings)
                    {
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).Text(item.ComponentName).FontSize(8);
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).AlignRight().Text(item.CalculatedAmount.ToString("N2")).FontSize(8);
                    }

                    // Total Gross Salary Subtotal
                    table.Cell().BorderTop(1f).BorderColor(Colors.Grey.Darken1).PaddingVertical(3).Text("Gross Salary").FontSize(8.5f).Bold();
                    table.Cell().BorderTop(1f).BorderColor(Colors.Grey.Darken1).PaddingVertical(3).AlignRight().Text(_model.GrossSalary.ToString("N2")).FontSize(8.5f).Bold();
                });
            });

            // Right: Deductions Table
            row.RelativeItem().Column(col =>
            {
                col.Item().Background(Colors.Grey.Lighten3).PaddingVertical(3).PaddingHorizontal(5)
                    .Text("DEDUCTIONS").FontSize(8.5f).Bold().FontColor(Colors.Red.Darken3);

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(3);
                        cd.RelativeColumn(1.8f);
                    });

                    table.Header(h =>
                    {
                        h.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).Text("Description").FontSize(7.5f).Bold();
                        h.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(2).AlignRight().Text("Amount (LKR)").FontSize(7.5f).Bold();
                    });

                    if (!deductions.Any())
                    {
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).Text("None").FontSize(8).FontColor(Colors.Grey.Darken1);
                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).AlignRight().Text("0.00").FontSize(8);
                    }
                    else
                    {
                        foreach (var item in deductions)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).Text(item.ComponentName).FontSize(8);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).PaddingVertical(2).AlignRight().Text(item.CalculatedAmount.ToString("N2")).FontSize(8);
                        }
                    }

                    // Total Deductions Subtotal
                    table.Cell().BorderTop(1f).BorderColor(Colors.Grey.Darken1).PaddingVertical(3).Text("Total Deductions").FontSize(8.5f).Bold();
                    table.Cell().BorderTop(1f).BorderColor(Colors.Grey.Darken1).PaddingVertical(3).AlignRight().Text(_model.DeductionTotal.ToString("N2")).FontSize(8.5f).Bold();
                });
            });
        });
    }

    // Builds the output for compose net salary card from the supplied data.
    private void ComposeNetSalaryCard(IContainer container)
    {
        container.Border(1f).BorderColor(Colors.Blue.Darken4).Background(Colors.Blue.Darken4).Padding(6).Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem().Text("NET TAKE-HOME SALARY").FontSize(10).Bold().FontColor(Colors.White);
                row.RelativeItem().AlignRight().Text($"LKR {_model.NetSalary:N2}").FontSize(13).Bold().FontColor(Colors.White);
            });

            col.Item().PaddingTop(2).Text($"Amount in Words: {_model.NetSalaryInWords}")
                .FontSize(7.5f).Italic().FontColor(Colors.Grey.Lighten3);
        });
    }

    // Builds the output for compose employer contributions from the supplied data.
    private void ComposeEmployerContributions(IContainer container)
    {
        var items = _model.EmployerContributionItems.ToList();

        container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten5).Padding(5).Column(col =>
        {
            col.Item().Row(r =>
            {
                r.RelativeItem().Text("Employer Contributions (Company Cost - Not Deducted from Salary)").FontSize(7.5f).Bold().FontColor(Colors.Grey.Darken3);
                r.ConstantItem(120).AlignRight().Text($"Total: LKR {_model.EmployerContributionTotal:N2}").FontSize(7.5f).Bold();
            });

            if (items.Any())
            {
                col.Item().PaddingTop(2).Row(r =>
                {
                    r.Spacing(10);
                    foreach (var item in items)
                    {
                        r.AutoItem().Text($"{item.ComponentName}: LKR {item.CalculatedAmount:N2}").FontSize(7).FontColor(Colors.Grey.Darken2);
                    }
                    r.AutoItem().Text($"Total Employer Payroll Cost: LKR {_model.EmployerPayrollCost:N2}").FontSize(7).Bold().FontColor(Colors.Grey.Darken3);
                });
            }
        });
    }

    // Builds the output for compose footer from the supplied data.
    private void ComposeFooter(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);
            col.Item().PaddingTop(3).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("Confidential: This is a computer-generated payslip and does not require a physical signature.").FontSize(6.5f).Italic().FontColor(Colors.Grey.Darken1);
                    c.Item().Text($"Generated on {DateTime.Now:dd-MMM-yyyy HH:mm:ss} | Record ID: {_model.PayrollRecordId}").FontSize(6f).FontColor(Colors.Grey.Darken1);
                });

                row.ConstantItem(120).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(s => s.FontSize(7).FontColor(Colors.Grey.Darken1));
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        });
    }
}
