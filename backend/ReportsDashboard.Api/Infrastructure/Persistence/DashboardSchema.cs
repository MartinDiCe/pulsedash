namespace ReportsDashboard.Infrastructure.Persistence;

/// <summary>Esquema del almacén, idempotente: se aplica en cada arranque y solo crea lo que falta.</summary>
internal static class DashboardSchema
{
    public const string Script = """
        IF SCHEMA_ID('dash') IS NULL EXEC('CREATE SCHEMA dash');
        IF OBJECT_ID('dash.Reports') IS NULL
        CREATE TABLE dash.Reports (
            Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Reports PRIMARY KEY,
            Name NVARCHAR(120) NOT NULL,
            Source VARCHAR(10) NOT NULL CONSTRAINT DF_Reports_Source DEFAULT 'sql',
            SqlDatabase NVARCHAR(128) NULL,
            Query NVARCHAR(MAX) NOT NULL CONSTRAINT DF_Reports_Query DEFAULT '',
            Cards NVARCHAR(MAX) NOT NULL CONSTRAINT DF_Reports_Cards DEFAULT '[]',
            RefreshedAt DATETIME2(3) NULL,
            RowTotal INT NOT NULL CONSTRAINT DF_Reports_RowTotal DEFAULT 0,
            QueryDurationMs INT NULL,
            TotalDurationMs INT NULL,
            Schedule NVARCHAR(200) NOT NULL CONSTRAINT DF_Reports_Schedule DEFAULT 'off',
            ScheduleError NVARCHAR(500) NULL,
            ScheduleAttemptAt DATETIME2(3) NULL);
        IF OBJECT_ID('dash.ReportRows') IS NULL
        CREATE TABLE dash.ReportRows (
            ReportId INT NOT NULL CONSTRAINT FK_ReportRows_Reports REFERENCES dash.Reports(Id) ON DELETE CASCADE,
            RowNumber INT NOT NULL,
            Body NVARCHAR(MAX) NOT NULL,
            CONSTRAINT PK_ReportRows PRIMARY KEY (ReportId, RowNumber));
        IF OBJECT_ID('dash.Boards') IS NULL
        CREATE TABLE dash.Boards (
            Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Boards PRIMARY KEY,
            Name NVARCHAR(120) NOT NULL);
        IF OBJECT_ID('dash.BoardReports') IS NULL
        CREATE TABLE dash.BoardReports (
            BoardId INT NOT NULL CONSTRAINT FK_BoardReports_Boards REFERENCES dash.Boards(Id) ON DELETE CASCADE,
            ReportId INT NOT NULL CONSTRAINT FK_BoardReports_Reports REFERENCES dash.Reports(Id) ON DELETE CASCADE,
            Position INT NOT NULL,
            Cards NVARCHAR(MAX) NOT NULL CONSTRAINT DF_BoardReports_Cards DEFAULT '[]',
            CONSTRAINT PK_BoardReports PRIMARY KEY (BoardId, ReportId));
        """;
}
