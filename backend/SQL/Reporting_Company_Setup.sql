-- ============================================================================
-- Script: Reporting_Company_Setup.sql
-- Module: Payroll / Reports Foundation
-- Feature: Authoritative Company Profile Table & Constraints
-- ============================================================================

USE [GroupProject];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

PRINT '==================================================================';
PRINT 'Starting Deployment of Reporting Company Setup';
PRINT '==================================================================';
GO

IF OBJECT_ID(N'[dbo].[GP_CompanyProfile]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GP_CompanyProfile] (
        [CompanyID]              INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [CompanyCode]            NVARCHAR(50)      NOT NULL,
        [CompanyName]            NVARCHAR(200)     NOT NULL,
        [RegistrationNumber]     NVARCHAR(100)     NULL,
        [TaxRegistrationNumber]  NVARCHAR(100)     NULL,
        [AddressLine1]           NVARCHAR(200)     NULL,
        [AddressLine2]           NVARCHAR(200)     NULL,
        [City]                   NVARCHAR(100)     NULL,
        [Country]                NVARCHAR(100)     NULL,
        [PostalCode]             NVARCHAR(20)      NULL,
        [Phone]                  NVARCHAR(50)      NULL,
        [Email]                  NVARCHAR(100)     NULL,
        [Website]                NVARCHAR(150)     NULL,
        [LogoPath]               NVARCHAR(255)     NULL,
        [CurrencyCode]           VARCHAR(10)       NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CurrencyCode] DEFAULT ('LKR'),
        [CurrencySymbol]         NVARCHAR(10)      NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CurrencySymbol] DEFAULT (N'Rs.'),
        [IsActive]               BIT               NOT NULL CONSTRAINT [DF_GP_CompanyProfile_IsActive] DEFAULT (1),
        [CreatedDate]            DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CreatedDate] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]              VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CreatedBy] DEFAULT ('System'),
        [UpdatedDate]            DATETIME2(7)      NOT NULL CONSTRAINT [DF_GP_CompanyProfile_UpdatedDate] DEFAULT (SYSUTCDATETIME()),
        [UpdatedBy]              VARCHAR(100)      NOT NULL CONSTRAINT [DF_GP_CompanyProfile_UpdatedBy] DEFAULT ('System')
    );
    PRINT '  + Created table [dbo].[GP_CompanyProfile]';
END
ELSE
BEGIN
    PRINT '  * Table [dbo].[GP_CompanyProfile] already exists. Reconciling schema columns...';

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'CompanyCode') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [CompanyCode] NVARCHAR(50) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CompanyCode] DEFAULT ('DEFAULT');

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'CompanyName') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [CompanyName] NVARCHAR(200) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CompanyName] DEFAULT ('Company Name');

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'RegistrationNumber') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [RegistrationNumber] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'TaxRegistrationNumber') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [TaxRegistrationNumber] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'AddressLine1') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [AddressLine1] NVARCHAR(200) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'AddressLine2') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [AddressLine2] NVARCHAR(200) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'City') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [City] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'Country') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [Country] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'PostalCode') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [PostalCode] NVARCHAR(20) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'Phone') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [Phone] NVARCHAR(50) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'Email') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [Email] NVARCHAR(100) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'Website') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [Website] NVARCHAR(150) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'LogoPath') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [LogoPath] NVARCHAR(255) NULL;

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'CurrencyCode') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [CurrencyCode] VARCHAR(10) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CurrencyCode] DEFAULT ('LKR');

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'CurrencySymbol') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [CurrencySymbol] NVARCHAR(10) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CurrencySymbol] DEFAULT (N'Rs.');

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'IsActive') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [IsActive] BIT NOT NULL CONSTRAINT [DF_GP_CompanyProfile_IsActive] DEFAULT (1);

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'CreatedDate') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [CreatedDate] DATETIME2(7) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CreatedDate] DEFAULT (SYSUTCDATETIME());

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'CreatedBy') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [CreatedBy] VARCHAR(100) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_CreatedBy] DEFAULT ('System');

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'UpdatedDate') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [UpdatedDate] DATETIME2(7) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_UpdatedDate] DEFAULT (SYSUTCDATETIME());

    IF COL_LENGTH(N'[dbo].[GP_CompanyProfile]', N'UpdatedBy') IS NULL
        ALTER TABLE [dbo].[GP_CompanyProfile] ADD [UpdatedBy] VARCHAR(100) NOT NULL CONSTRAINT [DF_GP_CompanyProfile_UpdatedBy] DEFAULT ('System');

    PRINT '  + Reconciled [dbo].[GP_CompanyProfile] schema columns.';
END
GO

-- Ensure Single-Active Unique Filtered Index
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes 
    WHERE name = N'UQ_GP_CompanyProfile_SingleActive' 
      AND object_id = OBJECT_ID(N'[dbo].[GP_CompanyProfile]')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UQ_GP_CompanyProfile_SingleActive]
    ON [dbo].[GP_CompanyProfile] ([IsActive])
    WHERE [IsActive] = 1;
    PRINT '  + Created unique filtered index [UQ_GP_CompanyProfile_SingleActive]';
END
GO

PRINT '==================================================================';
PRINT 'Reporting Company Setup Deployed Successfully.';
PRINT '==================================================================';
GO
