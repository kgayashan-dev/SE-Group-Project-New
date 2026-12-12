using System.Text;

namespace backend.Reports.Models;

// Defines the payslip report behavior and data used by this feature.
public class PayslipReportModel
{
    // Header & Identification
    public long PayrollRecordId { get; set; }
    public int PayrollPeriodId { get; set; }
    public string PeriodCode { get; set; } = string.Empty;
    public string PeriodName { get; set; } = string.Empty;
    public int PayrollYear { get; set; }
    public int PayrollMonth { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime? PaymentDate { get; set; }

    public int EmployeeId { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string? NIC { get; set; }
    public string? Email { get; set; }
    public int? DepartmentId { get; set; }
    public string DepartmentName { get; set; } = "Unassigned";
    public int? DesignationId { get; set; }
    public string DesignationName { get; set; } = "Staff";

    // Banking Details
    public string? BankName { get; set; }
    public string? BankAccountNumber { get; set; }
    public string? BankBranch { get; set; }

    // Attendance Baseline
    public decimal ScheduledWorkingDays { get; set; }
    public decimal WorkedDays { get; set; }
    public decimal PaidLeaveDays { get; set; }
    public decimal UnpaidLeaveDays { get; set; }
    public decimal AbsentDays { get; set; }
    public int OvertimeMinutes { get; set; }
    public decimal OvertimeAmount { get; set; }

    // Authoritative Financial Totals
    public decimal BasicSalary { get; set; }
    public decimal TotalEarnings { get; set; }
    public decimal AllowanceTotal { get; set; }
    public decimal DeductionTotal { get; set; }
    public decimal EmployeeContributionTotal { get; set; }
    public decimal EmployerContributionTotal { get; set; }
    public decimal GrossSalary { get; set; }
    public decimal TaxableEarnings { get; set; }
    public decimal PensionableEarnings { get; set; }
    public decimal NetSalary { get; set; }
    public decimal EmployerPayrollCost { get; set; }

    // Metadata
    public string PayrollStatus { get; set; } = string.Empty;
    public string ValidationStatus { get; set; } = string.Empty;
    public string PayslipNumber { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public DateTime? FinalizedDate { get; set; }
    public string? FinalizedBy { get; set; }
    public DateTime? ProcessedDate { get; set; }
    public string? ProcessedBy { get; set; }

    // Company Information
    public string CompanyName { get; set; } = string.Empty;
    public string CompanyAddress { get; set; } = string.Empty;
    public string CompanyPhone { get; set; } = string.Empty;
    public string CompanyEmail { get; set; } = string.Empty;
    public string CompanyRegistrationNumber { get; set; } = string.Empty;

    // Itemized lines
    public List<PayslipItemModel> Items { get; set; } = new();

    // Converts data through normalize type into the expected format.
    private static string NormalizeType(PayslipItemModel item)
    {
        var raw = (item.ComponentType ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(raw) && item.EmployerContribution)
            return "EMPLOYER_CONTRIBUTION";
        return raw;
    }

    /// <summary>
    /// Disjoint categorization: Earnings & Allowances (both gross-affecting and non-gross net-affecting).
    /// Zero overlap with deductions or employer contributions.
    /// </summary>
    public IEnumerable<PayslipItemModel> EarningsItems =>
        Items.Where(i => !i.EmployerContribution && (NormalizeType(i) == "EARNING" || NormalizeType(i) == "ALLOWANCE"));

    /// <summary>
    /// Disjoint categorization: Deductions.
    /// Zero overlap with earnings or employer contributions.
    /// </summary>
    public IEnumerable<PayslipItemModel> DeductionItems =>
        Items.Where(i => !i.EmployerContribution && NormalizeType(i) == "DEDUCTION");

    /// <summary>
    /// Disjoint categorization: Employer contributions (costs borne solely by employer).
    /// </summary>
    public IEnumerable<PayslipItemModel> EmployerContributionItems =>
        Items.Where(i => i.EmployerContribution || NormalizeType(i) == "EMPLOYER_CONTRIBUTION");

    /// <summary>
    /// Disjoint categorization: Informational / non-financial items.
    /// </summary>
    public IEnumerable<PayslipItemModel> InformationalItems =>
        Items.Where(i => !i.EmployerContribution
                      && NormalizeType(i) != "DEDUCTION"
                      && NormalizeType(i) != "EARNING"
                      && NormalizeType(i) != "ALLOWANCE"
                      && NormalizeType(i) != "EMPLOYER_CONTRIBUTION");

    public string NetSalaryInWords => MoneyToWordsConverter.ConvertToWords(NetSalary);

    /// <summary>
    /// Validates financial reconciliation before generating the payslip.
    /// Authoritative formula: NetSalary = GrossSalary - DeductionTotal + NonGrossNetEarnings.
    /// Verifies line item snapshot consistency, component type validity, and tolerance <= 0.05.
    /// </summary>
    public bool ValidateReconciliation(out string? error)
    {
        if (!IsFinalized || !string.Equals(PayrollStatus, "FINALIZED", StringComparison.OrdinalIgnoreCase))
        {
            error = "Cannot generate official payslip for unfinalized payroll record.";
            return false;
        }

        // 1. Verify component types
        var validTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "EARNING", "ALLOWANCE", "DEDUCTION", "EMPLOYER_CONTRIBUTION", "INFORMATIONAL"
        };

        foreach (var item in Items)
        {
            var norm = NormalizeType(item);
            if (!validTypes.Contains(norm))
            {
                error = $"Payslip item contains unrecognized or corrupted component type: '{item.ComponentType}' on '{item.ComponentName}'.";
                return false;
            }
        }

        // 2. Evaluate line item sums
        var lineGrossEarnings = Items
            .Where(i => !i.EmployerContribution && (NormalizeType(i) == "EARNING" || NormalizeType(i) == "ALLOWANCE") && i.GrossAffecting)
            .Sum(i => i.CalculatedAmount);

        var lineNonGrossNetEarnings = Items
            .Where(i => !i.EmployerContribution && (NormalizeType(i) == "EARNING" || NormalizeType(i) == "ALLOWANCE") && !i.GrossAffecting && i.NetAffecting)
            .Sum(i => i.CalculatedAmount);

        var lineNetDeductions = Items
            .Where(i => !i.EmployerContribution && NormalizeType(i) == "DEDUCTION" && i.NetAffecting)
            .Sum(i => i.CalculatedAmount);

        var lineEmployerContribs = Items
            .Where(i => i.EmployerContribution || NormalizeType(i) == "EMPLOYER_CONTRIBUTION")
            .Sum(i => i.CalculatedAmount);

        // 3. Header consistency checks
        var expectedGross = Math.Round(BasicSalary + TotalEarnings, 2);
        if (Math.Abs(expectedGross - GrossSalary) > 0.05m)
        {
            error = $"Gross salary reconciliation mismatch: Basic Salary ({BasicSalary:F2}) + Total Earnings ({TotalEarnings:F2}) = {expectedGross:F2}, but recorded Gross Salary is {GrossSalary:F2}.";
            return false;
        }

        if (Items.Count > 0)
        {
            if (Math.Abs(lineGrossEarnings - TotalEarnings) > 0.05m)
            {
                error = $"Itemized gross earnings sum ({lineGrossEarnings:F2}) does not reconcile with recorded Total Earnings ({TotalEarnings:F2}).";
                return false;
            }

            if (Math.Abs(lineNetDeductions - DeductionTotal) > 0.05m)
            {
                error = $"Itemized net deductions sum ({lineNetDeductions:F2}) does not reconcile with recorded Total Deductions ({DeductionTotal:F2}).";
                return false;
            }

            if (Math.Abs(lineEmployerContribs - EmployerContributionTotal) > 0.05m)
            {
                error = $"Itemized employer contributions sum ({lineEmployerContribs:F2}) does not reconcile with recorded Employer Contribution Total ({EmployerContributionTotal:F2}).";
                return false;
            }
        }

        // 4. Net salary reconciliation: GrossSalary - DeductionTotal + NonGrossNetEarnings = NetSalary
        var expectedNet = Math.Round(GrossSalary - DeductionTotal + lineNonGrossNetEarnings, 2);
        if (Math.Abs(expectedNet - NetSalary) > 0.05m)
        {
            error = $"Net salary reconciliation mismatch: Gross Salary ({GrossSalary:F2}) - Total Deductions ({DeductionTotal:F2}) + Non-Gross Net Earnings ({lineNonGrossNetEarnings:F2}) = {expectedNet:F2}, but recorded Net Salary is {NetSalary:F2}.";
            return false;
        }

        // 5. Employer payroll cost reconciliation: GrossSalary + EmployerContributionTotal = EmployerPayrollCost
        var expectedEmployerCost = Math.Round(GrossSalary + EmployerContributionTotal, 2);
        if (Math.Abs(expectedEmployerCost - EmployerPayrollCost) > 0.05m)
        {
            error = $"Employer payroll cost reconciliation mismatch: Gross Salary ({GrossSalary:F2}) + Employer Contributions ({EmployerContributionTotal:F2}) = {expectedEmployerCost:F2}, but recorded Employer Payroll Cost is {EmployerPayrollCost:F2}.";
            return false;
        }

        error = null;
        return true;
    }
}

// Defines the payslip item behavior and data used by this feature.
public class PayslipItemModel
{
    public long PayrollItemId { get; set; }
    public long PayrollRecordId { get; set; }
    public int? SalaryComponentId { get; set; }
    public string ComponentCode { get; set; } = string.Empty;
    public string ComponentName { get; set; } = string.Empty;
    public string ComponentType { get; set; } = string.Empty;
    public string CalculationType { get; set; } = string.Empty;
    public string? PercentageBase { get; set; }
    public decimal ConfiguredValue { get; set; }
    public decimal CalculationBaseAmount { get; set; }
    public decimal CalculatedAmount { get; set; }
    public int CalculationOrder { get; set; }
    public bool Taxable { get; set; }
    public bool Pensionable { get; set; }
    public bool GrossAffecting { get; set; }
    public bool NetAffecting { get; set; }
    public bool EmployerContribution { get; set; }
    public string? Remarks { get; set; }
}

// Defines the money to words converter behavior and data used by this feature.
public static class MoneyToWordsConverter
{
    private static readonly string[] Ones =
    {
        "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine",
        "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen",
        "Seventeen", "Eighteen", "Nineteen"
    };

    private static readonly string[] Tens =
    {
        "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"
    };

    private static readonly string[] Thousands = { "", "Thousand", "Million", "Billion", "Trillion" };

    // Converts data through convert to words into the expected format.
    public static string ConvertToWords(decimal number)
    {
        if (number <= 0)
            return "Zero Only";

        long intPart = (long)Math.Truncate(number);
        long decimalPart = (long)Math.Round((number - intPart) * 100);

        string words = ConvertToWordsHelper(intPart);
        if (string.IsNullOrWhiteSpace(words))
            words = "Zero";

        if (decimalPart > 0)
        {
            words += " and " + ConvertToWordsHelper(decimalPart) + " Cents";
        }

        return words + " Only";
    }

    // Converts data through convert to words helper into the expected format.
    private static string ConvertToWordsHelper(long number)
    {
        if (number == 0)
            return string.Empty;

        int i = 0;
        var words = new StringBuilder();

        while (number > 0)
        {
            if (number % 1000 != 0)
            {
                words.Insert(0, ConvertHundreds(number % 1000) + Thousands[i] + " ");
            }

            number /= 1000;
            i++;
        }

        return words.ToString().Trim();
    }

    // Converts data through convert hundreds into the expected format.
    private static string ConvertHundreds(long number)
    {
        if (number == 0)
            return string.Empty;

        if (number < 20)
            return Ones[number] + " ";

        if (number < 100)
            return Tens[number / 10] + " " + Ones[number % 10] + " ";

        return Ones[number / 100] + " Hundred " + ConvertHundreds(number % 100);
    }
}
