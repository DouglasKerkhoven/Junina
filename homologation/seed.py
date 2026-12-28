import os
import sqlite3

path = "/data/junina-homolog.db"
if os.path.exists(path):
    raise SystemExit("Refusing to overwrite an existing database")
os.chmod("/data", 0o777)
with sqlite3.connect(path) as db:
    db.execute("PRAGMA foreign_keys=ON")
    db.executescript("""
    CREATE TABLE Itens (
      Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, Descricao TEXT NOT NULL,
      Valor TEXT NOT NULL, Quantidade INTEGER NOT NULL, Ativo INTEGER NOT NULL DEFAULT 1);
    CREATE TABLE Venda (
      Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, ItemId INTEGER NOT NULL,
      DataVenda TEXT NOT NULL, Quantidade INTEGER NOT NULL, ValorTotal TEXT NOT NULL,
      FormaId INTEGER NOT NULL, FOREIGN KEY(ItemId) REFERENCES Itens(Id) ON DELETE NO ACTION);
    CREATE INDEX IX_Venda_ItemId ON Venda(ItemId);
    CREATE TABLE IdempotencyRecords (
      Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, IdempotencyKey TEXT NOT NULL,
      RequestHash TEXT NOT NULL, ResponseBody TEXT NOT NULL, ResponseStatusCode INTEGER NOT NULL,
      CreatedAtUtc TEXT NOT NULL);
    CREATE UNIQUE INDEX IX_IdempotencyRecords_IdempotencyKey ON IdempotencyRecords(IdempotencyKey);
    INSERT INTO Itens(Descricao, Valor, Quantidade, Ativo) VALUES ('Homolog Milho', '5.00', 100, 1);
    """)
    assert db.execute("PRAGMA integrity_check").fetchone()[0] == "ok"
    assert not db.execute("PRAGMA foreign_key_check").fetchall()
os.chmod(path, 0o666)
