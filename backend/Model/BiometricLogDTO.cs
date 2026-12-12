using System;
using System.Collections.Generic;

namespace backend.Model;

// Carries biometric punch item data between application layers.
public class BiometricPunchItemDTO
{
    public string? SourceRecordId { get; set; }
    public string BiometricEmployeeCode { get; set; } = string.Empty;
    public string PunchTime { get; set; } = string.Empty;
    public string? PunchType { get; set; } // IN, OUT
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }
    public string? Location { get; set; }
    public string? VerificationMethod { get; set; }
}

// Carries import biometric punch logs request data between application layers.
public class ImportBiometricPunchLogsRequest
{
    public List<BiometricPunchItemDTO> Punches { get; set; } = new();
}

// Carries import biometric punch logs response data between application layers.
public class ImportBiometricPunchLogsResponse
{
    public int TotalReceived { get; set; }
    public int InsertedCount { get; set; }
    public int SkippedDuplicateCount { get; set; }
    public int MatchedCount { get; set; }
    public int UnmatchedCount { get; set; }
}

// Defines the biometric log list query behavior and data used by this feature.
public class BiometricLogListQuery
{
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
    public string? BiometricEmployeeCode { get; set; }
    public bool? IsProcessed { get; set; }
    public bool? IsMatched { get; set; }
    public string? SearchText { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

// Carries biometric log item data between application layers.
public class BiometricLogItemDTO
{
    public long LogID { get; set; }
    public string? SourceRecordID { get; set; }
    public string BiometricEmployeeCode { get; set; } = string.Empty;
    public long? EmployeeID { get; set; }
    public string? EmployeeNumber { get; set; }
    public string? EmployeeName { get; set; }
    public string PunchTime { get; set; } = string.Empty;
    public string? PunchType { get; set; }
    public string? DeviceID { get; set; }
    public string? DeviceName { get; set; }
    public string? Location { get; set; }
    public string? VerificationMethod { get; set; }
    public bool IsProcessed { get; set; }
    public string? ProcessedTime { get; set; }
    public string? ProcessingErrorMessage { get; set; }
    public bool IsMatched { get; set; }
    public string CreatedDate { get; set; } = string.Empty;
}

// Carries unmatched biometric code data between application layers.
public class UnmatchedBiometricCodeDTO
{
    public string BiometricEmployeeCode { get; set; } = string.Empty;
    public int PunchCount { get; set; }
    public string? FirstPunchTime { get; set; }
    public string? LastPunchTime { get; set; }
    public string? SampleDeviceId { get; set; }
    public string? SampleLocation { get; set; }
}

// Carries mark biometric log processed request data between application layers.
public class MarkBiometricLogProcessedRequest
{
    public long LogId { get; set; }
    public bool IsProcessed { get; set; } = true;
    public string? ProcessingErrorMessage { get; set; }
}
