using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using MoeSemeinoeDrevo.Models;

namespace MoeSemeinoeDrevo.Data;

public sealed class FamilyRepository
{
    private readonly string cs;

    public FamilyRepository()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MoeSemeinoeDrevo");
        Directory.CreateDirectory(dir);
        cs = new SqliteConnectionStringBuilder { DataSource = Path.Combine(dir, "family.db") }.ToString();

        using var c = new SqliteConnection(cs);
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"CREATE TABLE IF NOT EXISTS Trees(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS People(
 Id INTEGER PRIMARY KEY AUTOINCREMENT, TreeId INTEGER NOT NULL, FullName TEXT NOT NULL,
 BirthDate TEXT, BirthPlace TEXT, MaidenName TEXT, DeathDate TEXT, DeathPlace TEXT,
 Notes TEXT, Evidence TEXT, ImportKey TEXT, PhotoPath TEXT,
 FOREIGN KEY(TreeId) REFERENCES Trees(Id));
CREATE TABLE IF NOT EXISTS Relationships(
 Id INTEGER PRIMARY KEY AUTOINCREMENT, PersonId INTEGER NOT NULL, RelatedPersonId INTEGER NOT NULL,
 RelationType TEXT NOT NULL, Notes TEXT, Evidence TEXT,
 FOREIGN KEY(PersonId) REFERENCES People(Id), FOREIGN KEY(RelatedPersonId) REFERENCES People(Id));
CREATE TABLE IF NOT EXISTS PersonLayout(PersonId INTEGER PRIMARY KEY, X REAL NOT NULL, Y REAL NOT NULL, FOREIGN KEY(PersonId) REFERENCES People(Id));";
        q.ExecuteNonQuery();

        EnsureColumn(c, "People", "MaidenName", "TEXT");
        EnsureColumn(c, "People", "DeathDate", "TEXT");
        EnsureColumn(c, "People", "DeathPlace", "TEXT");
        EnsureColumn(c, "People", "Notes", "TEXT");
        EnsureColumn(c, "People", "Evidence", "TEXT");
        EnsureColumn(c, "People", "ImportKey", "TEXT");
        EnsureColumn(c, "People", "PhotoPath", "TEXT");
        q.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS IX_People_ImportKey ON People(ImportKey)";
        q.ExecuteNonQuery();
        q.CommandText = "SELECT COUNT(*) FROM Trees";
        if (Convert.ToInt64(q.ExecuteScalar()) == 0)
        {
            q.CommandText = "INSERT INTO Trees(Name) VALUES('Синюшкины'),('Поповы'),('Родичевы'),('Копыловы')";
            q.ExecuteNonQuery();
        }
        SeedGenealogy();
        NormalizeUnverifiedPlaces();
    }

    private void NormalizeUnverifiedPlaces()
    {
        // Ранее в начальные данные попали неподтверждённые места рождения.
        // Убираем их и сохраняем семейные ориентиры только как примечания.
        using var c = new SqliteConnection(cs);
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"UPDATE People
SET BirthPlace = NULL,
    Notes = CASE
        WHEN ImportKey = 'sinyushkin-alexander-vladimirovich'
            THEN 'Семья связана с Коргашино; точное место рождения не установлено. В более раннем сообщении год рождения назывался как 1960-е; позднее уточнён 1959 год.'
        WHEN ImportKey = 'popov-viktor-sergeevich'
            THEN 'Отец Светланы Викторовны. Супруг Татьяны Андреевны Родичевой. Место рождения пока не установлено.'
        ELSE Notes END,
    Evidence = CASE
        WHEN ImportKey = 'sinyushkin-alexander-vladimirovich'
            THEN 'Позднее уточнение пользователя; связь семьи с Коргашино не подтверждает место рождения.'
        WHEN ImportKey = 'popov-viktor-sergeevich'
            THEN 'Семейные сведения пользователя; место рождения документально не подтверждено.'
        ELSE Evidence END
WHERE ImportKey IN ('sinyushkin-alexander-vladimirovich','popov-viktor-sergeevich')";
        q.ExecuteNonQuery();
    }

    private static void EnsureColumn(SqliteConnection c, string table, string column, string type)
    {
        using var q = c.CreateCommand();
        q.CommandText = $"PRAGMA table_info({table})";
        using var r = q.ExecuteReader();
        while (r.Read())
            if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                return;
        r.Close();
        q.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type}";
        q.ExecuteNonQuery();
    }

    private long EnsureTree(string name)
    {
        using var c = new SqliteConnection(cs);
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT Id FROM Trees WHERE Name=$name LIMIT 1";
        q.Parameters.AddWithValue("$name", name);
        var value = q.ExecuteScalar();
        if (value != null) return Convert.ToInt64(value);
        q.Parameters.Clear();
        q.CommandText = "INSERT INTO Trees(Name) VALUES($name); SELECT last_insert_rowid();";
        q.Parameters.AddWithValue("$name", name);
        return Convert.ToInt64(q.ExecuteScalar());
    }

    private long AddImportedPerson(string key, string tree, string fullName, string? birthDate = null,
        string? birthPlace = null, string? maidenName = null, string? deathDate = null,
        string? deathPlace = null, string? notes = null, string? evidence = null)
    {
        using var c = new SqliteConnection(cs);
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT Id FROM People WHERE ImportKey=$key";
        q.Parameters.AddWithValue("$key", key);
        var existing = q.ExecuteScalar();
        if (existing != null) return Convert.ToInt64(existing);

        var treeId = EnsureTree(tree);
        q.Parameters.Clear();
        q.CommandText = @"INSERT INTO People(TreeId,FullName,BirthDate,BirthPlace,MaidenName,DeathDate,DeathPlace,Notes,Evidence,ImportKey)
VALUES($tree,$name,$birth,$birthPlace,$maiden,$death,$deathPlace,$notes,$evidence,$key);
SELECT last_insert_rowid();";
        q.Parameters.AddWithValue("$tree", treeId);
        q.Parameters.AddWithValue("$name", fullName);
        q.Parameters.AddWithValue("$birth", (object?)birthDate ?? DBNull.Value);
        q.Parameters.AddWithValue("$birthPlace", (object?)birthPlace ?? DBNull.Value);
        q.Parameters.AddWithValue("$maiden", (object?)maidenName ?? DBNull.Value);
        q.Parameters.AddWithValue("$death", (object?)deathDate ?? DBNull.Value);
        q.Parameters.AddWithValue("$deathPlace", (object?)deathPlace ?? DBNull.Value);
        q.Parameters.AddWithValue("$notes", (object?)notes ?? DBNull.Value);
        q.Parameters.AddWithValue("$evidence", (object?)evidence ?? DBNull.Value);
        q.Parameters.AddWithValue("$key", key);
        return Convert.ToInt64(q.ExecuteScalar());
    }

    private void AddRelationship(long personId, long relatedId, string type, string? notes = null, string? evidence = null)
    {
        using var c = new SqliteConnection(cs);
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"INSERT INTO Relationships(PersonId,RelatedPersonId,RelationType,Notes,Evidence)
SELECT $p,$r,$type,$notes,$evidence
WHERE NOT EXISTS(SELECT 1 FROM Relationships WHERE PersonId=$p AND RelatedPersonId=$r AND RelationType=$type)";
        q.Parameters.AddWithValue("$p", personId);
        q.Parameters.AddWithValue("$r", relatedId);
        q.Parameters.AddWithValue("$type", type);
        q.Parameters.AddWithValue("$notes", (object?)notes ?? DBNull.Value);
        q.Parameters.AddWithValue("$evidence", (object?)evidence ?? DBNull.Value);
        q.ExecuteNonQuery();
    }

    private void SeedGenealogy()
    {
        var vladimir = AddImportedPerson("sinyushkin-vladimir-ilich", "Синюшкины", "Синюшкин Владимир Ильич",
            "1936", notes: "После войны служил танкистом в Советской армии.", evidence: "Семейное сообщение пользователя.");
        var elena = AddImportedPerson("sinyushkina-elena-pavlovna", "Синюшкины", "Елена Павловна Синюшкина",
            notes: "Жена Владимира Ильича. Фамилия до брака и даты неизвестны.", evidence: "Семейное сообщение пользователя.");
        var alexander = AddImportedPerson("sinyushkin-alexander-vladimirovich", "Синюшкины", "Синюшкин Александр Владимирович",
            "1959", notes: "Семья связана с Коргашино; точное место рождения не установлено. В более раннем сообщении год рождения назывался как 1960-е; позднее уточнён 1959 год.", evidence: "Позднее уточнение пользователя; связь семьи с Коргашино не подтверждает место рождения.");
        var yuri = AddImportedPerson("sinyushkin-yuri", "Синюшкины", "Юрий Синюшкин",
            notes: "Брат Владимира Ильича. По семейному рассказу сидел в тюрьме; даты, место и обстоятельства неизвестны.", evidence: "Семейное сообщение пользователя; детали не подтверждены.");
        var svetlana = AddImportedPerson("sinyushkina-svetlana-viktorovna", "Синюшкины", "Синюшкина Светлана Викторовна",
            "1961", "Орехово-Зуево", "Попова",
            notes: "Дочь Виктора Сергеевича Попова и Татьяны Андреевны (урождённой Родичевой); супруга Александра Владимировича Синюшкина.",
            evidence: "Семейные сведения пользователя.");

        var viktor = AddImportedPerson("popov-viktor-sergeevich", "Поповы", "Попов Виктор Сергеевич",
            "1937",
            notes: "Отец Светланы Викторовны. Супруг Татьяны Андреевны Родичевой. Место рождения пока не установлено.",
            evidence: "Семейные сведения пользователя; место рождения документально не подтверждено.");
        var sergey = AddImportedPerson("popov-sergey-vasilievich", "Поповы", "Попов Сергей Васильевич",
            notes: "Служил в авиационном полку во время Великой Отечественной войны; был ранен и потерял ногу. По семейному рассказу ушёл из семьи, жил со второй женой в деревне Боровки и там умер. Даты службы, ранения, смерти и сведения о части неизвестны.",
            evidence: "Семейный рассказ пользователя; документально не проверено.");

        var tatyanaAndreevna = AddImportedPerson("rodicheva-tatyana-andreevna", "Родичевы", "Родичева Татьяна Андреевна",
            "1938", "Калужская область, район Боровска; место называлось «село Торфразработки»",
            notes: "После брака — Попова Татьяна Андреевна. Супруга Виктора Сергеевича Попова, мать Светланы Викторовны. Точное название населённого пункта требует проверки.",
            evidence: "Семейные сведения пользователя; написание места передано со слов семьи.");
        var tatyanaVasilievna = AddImportedPerson("rodicheva-tatyana-vasilievna", "Родичевы", "Родичева Татьяна Васильевна",
            "1898-01-25", "предположительно Рязань", deathDate: "1976-11",
            deathPlace: "деревня Кириллово, Боровский район, Калужская область",
            notes: "Прабабушка пользователя. Супруга Андрея Кузьмича Родичева. Место рождения указано предположительно.",
            evidence: "Дата рождения и место рождения — семейные сведения; дата и место смерти сообщены пользователем.");
        var andrei = AddImportedPerson("rodichev-andrei-kuzmich", "Родичевы", "Родичев Андрей Кузьмич",
            "1902", "Боровск, Торфоболото",
            notes: "Супруг Татьяны Васильевны Родичевой. Рядовой, призван Боровским РВК, отправлен 19.08.1941 через станцию Мытищи. В источнике указан как пропавший без вести. Рассказ о побеге из плена — семейная версия; дата, место исчезновения и воинская часть неизвестны.",
            evidence: "Документальная запись: «Вспомним всех поимённо», с. 145, запись № 3; семейный рассказ о плене и побеге отдельно не подтверждён.");

        var marfa = AddImportedPerson("kopylova-marfa", "Копыловы", "Копылова Марфа",
            birthPlace: "село Липяги, Рязанская область",
            notes: "Бабушка пользователя по отцовской линии. Родная сестра Марии и Александры Копыловых. Супруга Сергея Васильевича Попова.",
            evidence: "Семейное сообщение пользователя.");
        var maria = AddImportedPerson("kopylova-maria", "Копыловы", "Копылова Мария",
            birthPlace: "село Липяги, Рязанская область",
            notes: "Родная сестра Марфы и Александры Копыловых.", evidence: "Семейное сообщение пользователя.");
        var alexandraK = AddImportedPerson("kopylova-alexandra", "Копыловы", "Копылова Александра",
            birthPlace: "село Липяги, Рязанская область",
            notes: "Родная сестра Марфы и Марии Копыловых.", evidence: "Семейное сообщение пользователя.");

        AddRelationship(vladimir, elena, "супруги", evidence: "Семейное сообщение пользователя.");
        AddRelationship(vladimir, alexander, "родитель", evidence: "Семейное сообщение пользователя.");
        AddRelationship(vladimir, yuri, "брат/сестра", evidence: "Юрий назван братом Владимира Ильича.");
        AddRelationship(alexander, svetlana, "супруги", evidence: "Семейное сообщение пользователя.");
        AddRelationship(viktor, tatyanaAndreevna, "супруги", evidence: "Семейное сообщение пользователя.");
        AddRelationship(viktor, svetlana, "родитель", evidence: "Светлана названа дочерью Виктора Сергеевича.");
        AddRelationship(tatyanaAndreevna, svetlana, "родитель", evidence: "Светлана названа дочерью Татьяны Андреевны.");
        AddRelationship(tatyanaVasilievna, andrei, "супруги", evidence: "Семейное сообщение и документальная запись о супруге.");
        AddRelationship(tatyanaVasilievna, tatyanaAndreevna, "родитель", "Связь внесена по указанию, что Татьяна Васильевна — прабабушка; точное документальное подтверждение родства не найдено.", "Семейная родословная; требует проверки.");
        AddRelationship(marfa, maria, "сиблинг", evidence: "Семейное сообщение пользователя: родные сёстры.");
        AddRelationship(marfa, alexandraK, "сиблинг", evidence: "Семейное сообщение пользователя: родные сёстры.");
        AddRelationship(maria, alexandraK, "сиблинг", evidence: "Семейное сообщение пользователя: родные сёстры.");
        AddRelationship(marfa, sergey, "супруги", evidence: "Семейное сообщение пользователя.");
    }

    public List<FamilyTree> GetTrees()
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand(); q.CommandText = "SELECT Id,Name FROM Trees ORDER BY Name";
        using var r = q.ExecuteReader(); var result = new List<FamilyTree>();
        while (r.Read()) result.Add(new() { Id = r.GetInt64(0), Name = r.GetString(1) });
        return result;
    }

    public void AddTree(string name)
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand(); q.CommandText = "INSERT INTO Trees(Name) VALUES($name)";
        q.Parameters.AddWithValue("$name", name); q.ExecuteNonQuery();
    }

    public List<Person> GetPeople(long treeId)
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"SELECT Id,TreeId,FullName,BirthDate,BirthPlace,MaidenName,DeathDate,DeathPlace,Notes,Evidence,PhotoPath
FROM People WHERE TreeId=$id ORDER BY FullName";
        q.Parameters.AddWithValue("$id", treeId);
        using var r = q.ExecuteReader(); var result = new List<Person>();
        while (r.Read())
            result.Add(new()
            {
                Id = r.GetInt64(0), TreeId = r.GetInt64(1), FullName = r.GetString(2),
                BirthDate = r.IsDBNull(3) ? null : r.GetString(3),
                BirthPlace = r.IsDBNull(4) ? null : r.GetString(4),
                MaidenName = r.IsDBNull(5) ? null : r.GetString(5),
                DeathDate = r.IsDBNull(6) ? null : r.GetString(6),
                DeathPlace = r.IsDBNull(7) ? null : r.GetString(7),
                Notes = r.IsDBNull(8) ? null : r.GetString(8),
                Evidence = r.IsDBNull(9) ? null : r.GetString(9),
                PhotoPath = r.IsDBNull(10) ? null : r.GetString(10)
            });
        return result;
    }

    public List<Person> GetAllPeople()
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT Id,TreeId,FullName,BirthDate,BirthPlace,MaidenName,DeathDate,DeathPlace,Notes,Evidence,PhotoPath FROM People ORDER BY TreeId,FullName";
        using var r = q.ExecuteReader(); var result = new List<Person>();
        while (r.Read())
            result.Add(new()
            {
                Id = r.GetInt64(0), TreeId = r.GetInt64(1), FullName = r.GetString(2),
                BirthDate = r.IsDBNull(3) ? null : r.GetString(3),
                BirthPlace = r.IsDBNull(4) ? null : r.GetString(4),
                MaidenName = r.IsDBNull(5) ? null : r.GetString(5),
                DeathDate = r.IsDBNull(6) ? null : r.GetString(6),
                DeathPlace = r.IsDBNull(7) ? null : r.GetString(7),
                Notes = r.IsDBNull(8) ? null : r.GetString(8),
                Evidence = r.IsDBNull(9) ? null : r.GetString(9),
                PhotoPath = r.IsDBNull(10) ? null : r.GetString(10)
            });
        return result;
    }

    public List<Relationship> GetRelationships()
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT Id,PersonId,RelatedPersonId,RelationType,Notes,Evidence FROM Relationships ORDER BY Id";
        using var r = q.ExecuteReader(); var result = new List<Relationship>();
        while (r.Read())
            result.Add(new()
            {
                Id = r.GetInt64(0), PersonId = r.GetInt64(1), RelatedPersonId = r.GetInt64(2),
                RelationType = r.GetString(3),
                Notes = r.IsDBNull(4) ? null : r.GetString(4),
                Evidence = r.IsDBNull(5) ? null : r.GetString(5)
            });
        return result;
    }


    public Dictionary<long, (double X, double Y)> GetPersonLayout()
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT PersonId,X,Y FROM PersonLayout";
        using var r = q.ExecuteReader();
        var result = new Dictionary<long, (double X, double Y)>();
        while (r.Read()) result[r.GetInt64(0)] = (r.GetDouble(1), r.GetDouble(2));
        return result;
    }

    public void SavePersonPosition(long personId, double x, double y)
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"INSERT INTO PersonLayout(PersonId,X,Y) VALUES($id,$x,$y)
ON CONFLICT(PersonId) DO UPDATE SET X=excluded.X,Y=excluded.Y";
        q.Parameters.AddWithValue("$id", personId);
        q.Parameters.AddWithValue("$x", x);
        q.Parameters.AddWithValue("$y", y);
        q.ExecuteNonQuery();
    }


    public void AddRelationshipManual(long personId, long relatedPersonId, string relationType)
    {
        if (personId == relatedPersonId) throw new ArgumentException("Нельзя связать человека с самим собой.");
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"INSERT INTO Relationships(PersonId,RelatedPersonId,RelationType)
SELECT $p,$r,$type WHERE NOT EXISTS(
 SELECT 1 FROM Relationships WHERE PersonId=$p AND RelatedPersonId=$r AND RelationType=$type)";
        q.Parameters.AddWithValue("$p", personId);
        q.Parameters.AddWithValue("$r", relatedPersonId);
        q.Parameters.AddWithValue("$type", relationType);
        q.ExecuteNonQuery();
        if (relationType == "супруги")
        {
            q.Parameters.Clear();
            q.CommandText = @"INSERT INTO Relationships(PersonId,RelatedPersonId,RelationType)
SELECT $p,$r,'супруги' WHERE NOT EXISTS(
 SELECT 1 FROM Relationships WHERE PersonId=$p AND RelatedPersonId=$r AND RelationType='супруги')";
            q.Parameters.AddWithValue("$p", relatedPersonId);
            q.Parameters.AddWithValue("$r", personId);
            q.ExecuteNonQuery();
        }
    }

    public void DeleteRelationship(long relationshipId)
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "DELETE FROM Relationships WHERE Id=$id";
        q.Parameters.AddWithValue("$id", relationshipId);
        q.ExecuteNonQuery();
    }

    public void UpdatePerson(Person person)
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand();
        q.CommandText = @"UPDATE People SET FullName=$name,BirthDate=$birth,BirthPlace=$birthPlace,
MaidenName=$maiden,DeathDate=$death,DeathPlace=$deathPlace,Notes=$notes,Evidence=$evidence,PhotoPath=$photo
WHERE Id=$id";
        q.Parameters.AddWithValue("$id", person.Id);
        q.Parameters.AddWithValue("$name", person.FullName);
        q.Parameters.AddWithValue("$birth", (object?)person.BirthDate ?? DBNull.Value);
        q.Parameters.AddWithValue("$birthPlace", (object?)person.BirthPlace ?? DBNull.Value);
        q.Parameters.AddWithValue("$maiden", (object?)person.MaidenName ?? DBNull.Value);
        q.Parameters.AddWithValue("$death", (object?)person.DeathDate ?? DBNull.Value);
        q.Parameters.AddWithValue("$deathPlace", (object?)person.DeathPlace ?? DBNull.Value);
        q.Parameters.AddWithValue("$notes", (object?)person.Notes ?? DBNull.Value);
        q.Parameters.AddWithValue("$evidence", (object?)person.Evidence ?? DBNull.Value);
        q.Parameters.AddWithValue("$photo", (object?)person.PhotoPath ?? DBNull.Value);
        q.ExecuteNonQuery();
    }

    public void AddPerson(long treeId, string fullName)
    {
        using var c = new SqliteConnection(cs); c.Open();
        using var q = c.CreateCommand(); q.CommandText = "INSERT INTO People(TreeId,FullName) VALUES($id,$name)";
        q.Parameters.AddWithValue("$id", treeId); q.Parameters.AddWithValue("$name", fullName); q.ExecuteNonQuery();
    }
}