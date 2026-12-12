using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// Carries insert or update employee shift assignment request data between application layers.
public class InsertOrUpdateEmployeeShiftAssignmentRequest
{
    [Required]
    [RegularExpression("^[I|U|i|u]$", ErrorMessage = "Action must be 'I' (Insert) or 'U' (Update).")]
    public string Action { get; set; } = "I";

    public int? AssignmentId { get; set; }

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid positive EmployeeId is required.")]
    public int EmployeeId { get; set; }

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid positive ShiftId is required.")]
    public int ShiftId { get; set; }

    [Required]
    public string EffectiveFrom { get; set; } = string.Empty;

    public string? EffectiveTo { get; set; }

    [MaxLength(50)]
    public string? AssignmentType { get; set; } = "REGULAR";

    [MaxLength(500)]
    public string? Remarks { get; set; }

    public bool? IsActive { get; set; } = true;

    /// <summary>
    /// When true, automatically ends any existing overlapping active assignment for the employee as of EffectiveFrom - 1 day.
    /// </summary>
    public bool? AutoEndPrevious { get; set; } = false;
}

// Carries end employee shift assignment request data between application layers.
public class EndEmployeeShiftAssignmentRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid positive AssignmentId is required.")]
    public int AssignmentId { get; set; }

    public string? EffectiveTo { get; set; }

    [MaxLength(500)]
    public string? Remarks { get; set; }
}

// Carries update employee shift assignment status request data between application layers.
public class UpdateEmployeeShiftAssignmentStatusRequest
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid positive AssignmentId is required.")]
    public int AssignmentId { get; set; }

    [Required]
    public bool IsActive { get; set; }
}

// Carries bulk assign employee shifts request data between application layers.
public class BulkAssignEmployeeShiftsRequest
{
    [Required]
    [MinLength(1, ErrorMessage = "At least one EmployeeId is required.")]
    public List<int> EmployeeIds { get; set; } = new();

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Valid positive ShiftId is required.")]
    public int ShiftId { get; set; }

    [Required]
    public string EffectiveFrom { get; set; } = string.Empty;

    public string? EffectiveTo { get; set; }

    [MaxLength(50)]
    public string? AssignmentType { get; set; } = "REGULAR";

    [MaxLength(500)]
    public string? Remarks { get; set; }

    public string? ConflictStrategy { get; set; } = "SKIP"; // "SKIP" or "FAIL_ALL"
}

// Carries get employee shift assignment list filter request data between application layers.
public class GetEmployeeShiftAssignmentListFilterRequest
{
    public string? SearchText { get; set; }
    public int? DepartmentId { get; set; }
    public int? EmployeeId { get; set; }
    public int? ShiftId { get; set; }
    public string? StatusFilter { get; set; } // ALL, CURRENT, FUTURE, ENDED, INACTIVE
    public string? EffectiveDate { get; set; }
}
