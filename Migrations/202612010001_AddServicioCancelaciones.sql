-- Aplicar una sola vez sobre la base SQLite de CarWash.
CREATE TABLE IF NOT EXISTS ServicioCancelaciones (
    Id INTEGER NOT NULL CONSTRAINT PK_ServicioCancelaciones PRIMARY KEY AUTOINCREMENT,
    IdTurnoServicio INTEGER NOT NULL,
    IdTurno INTEGER NOT NULL,
    IdServicio INTEGER NOT NULL,
    NombreServicio TEXT NOT NULL,
    NumeroTurno TEXT NULL,
    FechaHoraCancelacionUtc TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_ServicioCancelaciones_FechaHoraCancelacionUtc_Id
    ON ServicioCancelaciones (FechaHoraCancelacionUtc, Id);
