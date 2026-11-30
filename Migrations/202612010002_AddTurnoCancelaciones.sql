-- Apply once to the CarWash SQLite database.
CREATE TABLE IF NOT EXISTS TurnoCancelaciones (
    Id INTEGER NOT NULL CONSTRAINT PK_TurnoCancelaciones PRIMARY KEY AUTOINCREMENT,
    IdTurno INTEGER NOT NULL,
    NumeroTurno TEXT NULL,
    Observacion TEXT NOT NULL,
    ServiciosJson TEXT NOT NULL,
    SaldoPendienteAnulado TEXT NOT NULL,
    FechaHoraCancelacionUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS IX_TurnoCancelaciones_IdTurno
    ON TurnoCancelaciones (IdTurno);

CREATE INDEX IF NOT EXISTS IX_TurnoCancelaciones_FechaHoraCancelacionUtc_Id
    ON TurnoCancelaciones (FechaHoraCancelacionUtc, Id);
