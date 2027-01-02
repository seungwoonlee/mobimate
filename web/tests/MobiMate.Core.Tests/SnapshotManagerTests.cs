using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace MobiMate.Tests;

public class SnapshotManagerTests : IDisposable
{
    private readonly string _testDir;

    public SnapshotManagerTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "MobiMateTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDir))
            {
                Directory.Delete(_testDir, true);
            }
        }
        catch
        {
            // 임시 디렉터리 정리 무해 처리
        }
    }

    [Fact]
    public void StoragePath_DefaultsToWebOnlyAppDataFolder()
    {
        // [TST-01 변경] 웹앱은 WPF판과 데이터를 분리해 %APPDATA%\MobiMateWeb 를 쓴다.
        // 실제 폴더를 만들지 않도록 인스턴스를 만들지 않고 경로 값만 확인한다.
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Assert.Equal(Path.Combine(appData, "MobiMateWeb"), SnapshotManager.DefaultStorageDirectory);
        Assert.Equal(Path.Combine(appData, "MobiMate"), SnapshotManager.WpfStorageDirectory);
        Assert.NotEqual(SnapshotManager.DefaultStorageDirectory, SnapshotManager.WpfStorageDirectory);
    }

    [Fact]
    public void ImportMissingFrom_CopiesOnlyMissingFiles_AndNeverTouchesSource()
    {
        var wpfDir = Path.Combine(_testDir, "wpf");
        var webDir = Path.Combine(_testDir, "web");
        Directory.CreateDirectory(wpfDir);
        var src = new SnapshotManager(wpfDir);
        src.SetCustomName("아이라", "격투가", "별명");
        src.SaveSnapshotsNow();
        var before = Directory.GetFiles(wpfDir).ToDictionary(f => f, File.ReadAllText);

        var web = new SnapshotManager(webDir);
        Assert.True(web.ImportMissingFrom(wpfDir) >= 1);
        Assert.Equal("별명", web.GetProfileByKey("아이라_격투가")?.CustomName);

        // 이미 있는 파일은 다시 가져오지 않는다 (파일별 규칙)
        Assert.Equal(0, web.ImportMissingFrom(wpfDir));

        // 원본은 바뀌지 않는다
        web.SetCustomName("아이라", "격투가", "웹에서 바꿈");
        web.SaveSnapshotsNow();
        foreach (var (file, text) in before) Assert.Equal(text, File.ReadAllText(file));
    }

    [Fact]
    public void LoadSnapshots_WhenFileDoesNotExist_StartsCleanlyWithoutError()
    {
        var manager = new SnapshotManager(_testDir);

        Assert.NotNull(manager);
        Assert.Null(manager.GetProfileByKey("TestRealm_Warrior"));
    }

    [Fact]
    public void LoadSnapshots_WhenFileIsZeroBytes_QuarantinesAndStartsCleanly()
    {
        var snapFile = Path.Combine(_testDir, "character_snapshots.json");
        File.WriteAllBytes(snapFile, Array.Empty<byte>()); // 0바이트 손상 파일

        var manager = new SnapshotManager(_testDir);

        Assert.NotNull(manager);
        // 손상 파일이 .corrupted.*.bak으로 백업 격리되었는지 확인
        var bakFiles = Directory.GetFiles(_testDir, "character_snapshots.json.corrupted.*.bak");
        Assert.Single(bakFiles);
    }

    [Fact]
    public void LoadSnapshots_WhenJsonIsCorrupted_QuarantinesAndStartsCleanly()
    {
        var snapFile = Path.Combine(_testDir, "character_snapshots.json");
        var dbFile = Path.Combine(_testDir, "character_history_db.json");

        // 깨진 JSON 문법 작성
        File.WriteAllText(snapFile, "{ broken_json : [[[");
        File.WriteAllText(dbFile, "NOT_EVEN_JSON");

        var manager = new SnapshotManager(_testDir);

        Assert.NotNull(manager);
        Assert.Null(manager.GetProfileByKey("Realm_Job"));

        // 두 파일 모두 .corrupted.*.bak으로 안전 격리되었는지 확인
        var snapBaks = Directory.GetFiles(_testDir, "character_snapshots.json.corrupted.*.bak");
        var dbBaks = Directory.GetFiles(_testDir, "character_history_db.json.corrupted.*.bak");
        Assert.Single(snapBaks);
        Assert.Single(dbBaks);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("\0\0\0\0")]   // 정전 뒤 0으로 채워진 파일
    public void DamagedDb_IsRestoredFromTheBackup_AndSurvivesTheNextSaves(string damaged)
    {
        var m = new SnapshotManager(_testDir);
        m.SetCustomName("류트", "전사", "하나");
        m.SetCustomName("류트", "궁수", "둘");   // 두 번째 저장이 .bak을 남긴다
        var db = Path.Combine(_testDir, "character_history_db.json");
        File.WriteAllText(db, damaged);

        Assert.Equal("하나", new SnapshotManager(_testDir).GetProfileByKey("류트_전사")!.CustomName);
        Assert.Single(Directory.GetFiles(_testDir, "character_history_db.json.corrupted.*.bak"));

        var again = new SnapshotManager(_testDir);   // 저장하기 전에 다시 켜도 남아 있다
        again.SetCustomName("류트", "마법사", "셋");
        again.SetCustomName("류트", "음유시인", "넷");
        Assert.Equal("하나", new SnapshotManager(_testDir).GetProfileByKey("류트_전사")!.CustomName);
    }

    [Fact]
    public void DamagedDb_WhileRunning_KeepsTheNewerMemory_NotTheOlderBackup()
    {
        var m = new SnapshotManager(_testDir);
        m.SetCustomName("류트", "전사", "옛이름");
        m.SetCustomName("류트", "전사", "새이름");
        File.WriteAllText(Path.Combine(_testDir, "character_history_db.json"), "{ broken");
        m.RefreshExternal();
        Assert.Equal("새이름", m.GetProfileByKey("류트_전사")!.CustomName);
    }

    [Fact]
    public void ReturnedProfiles_AreCopies_SoNewRecordsDoNotChangeThem()
    {
        var m = new SnapshotManager(_testDir);
        m.SetCustomName("류트", "전사", "하나");
        m.GetAllProfiles().Single().History.Add(new CharacterHistoryRecord());
        m.GetProfileByKey("류트_전사")!.History.Add(new CharacterHistoryRecord());
        Assert.Empty(m.GetProfileByKey("류트_전사")!.History);
    }

    [Fact]
    public void SaveCustomPersona_WhenTheListCannotBeRead_KeepsTheOldOnes()
    {
        var m = new SnapshotManager(_testDir);
        Assert.True(m.SaveCustomPersona(new CustomPersona { Name = "하나" }));
        using (new FileStream(Path.Combine(_testDir, "custom_personas.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(m.SaveCustomPersona(new CustomPersona { Name = "둘" }));
        Assert.True(m.SaveCustomPersona(new CustomPersona { Name = "셋" }));
        Assert.Equal(new[] { "하나", "셋" }, m.LoadCustomPersonas().Select(x => x.Name));
    }

    [Fact]
    public void Save_KeepsSevenDaysOfHistory_AndTheLastRecordOfEachOlderDay()
    {
        var today = DateTime.Today;
        var history = new List<CharacterHistoryRecord>
        {
            new() { Timestamp = today.AddDays(-9).AddHours(1), Gold = 1 },
            new() { Timestamp = today.AddDays(-9).AddHours(5), Gold = 2 },
            new() { Timestamp = today.AddDays(-8).AddHours(1), Gold = 3 },
            new() { Timestamp = today.AddDays(-8).AddHours(23), Gold = 4 },
            new() { Timestamp = today.AddDays(-7), Gold = 5 },
            new() { Timestamp = today.AddDays(-7).AddHours(1), Gold = 6 },
            new() { Timestamp = today, Gold = 7 },
        };
        new JsonFileStore().Save(Path.Combine(_testDir, "character_history_db.json"), new List<CharacterProfile>
        {
            new() { CharacterKey = "류트_전사", RealmName = "류트", JobName = "전사", History = history },
        });
        new SnapshotManager(_testDir).SaveSnapshotsNow();

        var kept = new SnapshotManager(_testDir).GetProfileByKey("류트_전사")!.History.Select(h => h.Gold);
        Assert.Equal(new long[] { 2, 4, 5, 6, 7 }, kept);
    }

    [Fact]
    public void SaveSnapshotsNow_And_Reload_PreservesDataCorrectly()
    {
        var manager1 = new SnapshotManager(_testDir);
        manager1.SetCustomName("류트", "전사", "슈퍼파이터");

        var info = new CharacterInfo(
            Title: "초보자",
            RealmName: "류트",
            Level: 50,
            JobName: "전사",
            CombatScore: new ScoreVal("전투력", 30000),
            LivingScore: null,
            AttractivenessScore: null,
            DecorScore: null,
            HealthMax: null,
            AttackPower: null,
            DefencePower: null,
            ArcaneResistance: null,
            STR: null,
            DEX: null,
            INT: null,
            LUCK: null,
            WILL: null,
            PaladinStats: null,
            Vitals: new VitalsInfo(1000, 1000, 500.0, 1000.0, 100, 100, 0)
        );

        var currencies = new System.Collections.Generic.List<CurrencyItem>
        {
            new("골드", 1000000),
            new("정령의 날개", 50)
        };

        manager1.UpdateSnapshot(info, currencies, null);
        manager1.SaveSnapshotsNow();

        // 새로 생성하여 로드 검증
        var manager2 = new SnapshotManager(_testDir);
        var profile = manager2.GetProfileByKey("류트_전사");
        Assert.NotNull(profile);
        Assert.Equal("슈퍼파이터", profile.CustomName);
        Assert.Single(profile.History);
        Assert.Equal(30000, profile.History[0].CombatScore);
        Assert.Equal(1000000, profile.History[0].Gold);
    }
}
