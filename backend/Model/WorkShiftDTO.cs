using System;
using System.ComponentModel.DataAnnotations;

namespace backend.Model;

// Carries insert or update work shift request data between application layers.
public class InsertOrUpdateWorkShiftRequest
{
    [Required]
    public string Action { get; set; } = "I"; // "I" = Insert, "U" = Update

    public int? ShiftId { get; set; }

    [Required]
    [MaxLength(50)]
    public string ShiftCode { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string ShiftName { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    public string StartTime { get; set; } = string.Empty; // Format: "HH:mm" or "HH:mm:ss"

    [Required]
    public string EndTime { get; set; } = string.Empty;   // Format: "HH:mm" or "HH:mm:ss"

    [Range(0, 1440)]
    public int BreakDurationMinutes { get; set; } = 0;

    [Range(0, 360)]
    public int LateGraceMinutes { get; set; } = 0;

    [Range(0, 360)]
    public int EarlyDepartureGraceMinutes { get; set; } = 0;

    [Range(0, 1440)]
    public int? MinimumFullDayMinutes { get; set; }

    [Range(0, 1440)]
    public int? MinimumHalfDayMinutes { get; set; }

    public bool IsOvernightShift { get; set; } = false;

    public bool IsMonday { get; set; } = true;
    public bool IsTuesday { get; set; } = true;
    public bool IsWednesday { get; set; } = true;
    public bool IsThursday { get; set; } = true;
    public bool IsFriday { get; set; } = true;
    public bool IsSaturday { get; set; } = false;
    public bool IsSunday { get; set; } = false;

    public bool? IsActive { get; set; } = true;
}

// Carries get work shift list filter request data between application layers.
public class GetWorkShiftListFilterRequest
{
    public string? SearchText { get; set; }
    public bool? IsActive { get; set; }
    public bool? IsOvernightShift { get; set; }
}

// Carries update work shift status request data between application layers.
public class UpdateWorkShiftStatusRequest
{
    [Required]
    public int ShiftId { get; set; }

    [Required]
    public bool IsActive { get; set; }
}

// Carries work shift response data between application layers.
public class WorkShiftResponseDTO
{
    public int ShiftId { get; set; }
    public string ShiftCode { get; set; } = string.Empty;
    public string ShiftName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string StartTime { get; set; } = string.Empty;
    public string EndTime { get; set; } = string.Empty;
    public string StartTimeFormatted { get; set; } = string.Empty;
    public string EndTimeFormatted { get; set; } = string.Empty;
    public int BreakDurationMinutes { get; set; }
    public int LateGraceMinutes { get; set; }
    public int EarlyDepartureGraceMinutes { get; set; }
    public int? MinimumFullDayMinutes { get; set; }
    public int? MinimumHalfDayMinutes { get; set; }
    public bool IsOvernightShift { get; set; }
    public bool IsMonday { get; set; }
    public bool IsTuesday { get; set; }
    public bool IsWednesday { get; set; }
    public bool IsThursday { get; set; }
    public bool IsFriday { get; set; }
    public bool IsSaturday { get; set; }
    public bool IsSunday { get; set; }
    public int GrossMinutes { get; set; }
    public int NetWorkMinutes { get; set; }
    public string WorkingDaysSummary { get; set; } = string.Empty;
    public int WorkingDaysCount { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedDate { get; set; }
    public string? UpdatedBy { get; set; }
}
