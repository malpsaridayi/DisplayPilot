using DisplayPilot.Integrations;

namespace DisplayPilot.Integrations.Tests;

[TestClass]
public class AudioProfileManagerTests
{
    private const string Monitor = "monitor-id";
    private const string Tv = "tv-id";

    [TestMethod]
    public void ConsoleThenDesktopRestoresBothRolesAcrossManagerRestart()
    {
        var endpoints = new FakeEndpoints();
        var store = new MemoryStore();
        var manager = new AudioProfileManager(endpoints, store);
        var before = manager.CaptureBeforeConsole();
        endpoints.Outputs.Add(new(Tv, "1 - Example TV (AMD High Definition Audio Device)"));

        Assert.IsTrue(manager.ApplyConsole(before, "Example TV").Success);
        Assert.AreEqual(Tv, endpoints.GetDefault(AudioRole.Console));
        Assert.AreEqual(Tv, endpoints.GetDefault(AudioRole.Multimedia));

        var restarted = new AudioProfileManager(endpoints, store);
        Assert.IsTrue(restarted.ApplyDesktop().Success);
        Assert.AreEqual(Monitor, endpoints.GetDefault(AudioRole.Console));
        Assert.AreEqual(Monitor, endpoints.GetDefault(AudioRole.Multimedia));
        Assert.IsNull(store.Value);
    }

    [TestMethod]
    public void MissingTvDoesNotChangeAudioOrSavePriorDevice()
    {
        var endpoints = new FakeEndpoints();
        var store = new MemoryStore();
        var manager = new AudioProfileManager(endpoints, store);

        Assert.IsFalse(manager.ApplyConsole(manager.CaptureBeforeConsole(), "Example TV").Success);
        Assert.AreEqual(Monitor, endpoints.GetDefault(AudioRole.Multimedia));
        Assert.IsNull(store.Value);
        Assert.AreEqual(0, endpoints.WriteCount);
    }

    [TestMethod]
    public void UnavailablePreviousOutputKeepsRecoveryRecord()
    {
        var endpoints = new FakeEndpoints();
        endpoints.Outputs.Add(new(Tv, "1 - Example TV (AMD High Definition Audio Device)"));
        var store = new MemoryStore { Value = new(Monitor, Monitor) };
        endpoints.Outputs.RemoveAll(x => x.Id == Monitor);
        endpoints.ConsoleId = Tv;
        endpoints.MultimediaId = Tv;

        Assert.IsFalse(new AudioProfileManager(endpoints, store).ApplyDesktop().Success);
        Assert.AreEqual(Tv, endpoints.MultimediaId);
        Assert.IsNotNull(store.Value);
        Assert.AreEqual(0, endpoints.WriteCount);
    }


    [TestMethod]
    public void ConsoleAudioFollowsTheConsoleDisplayNameNotAFixedModel()
    {
        var endpoints = new FakeEndpoints();
        var store = new MemoryStore();
        var manager = new AudioProfileManager(endpoints, store);
        var before = manager.CaptureBeforeConsole();
        endpoints.Outputs.Add(new(Tv, "2 - LG OLED C3 (NVIDIA High Definition Audio)"));

        Assert.IsTrue(manager.ApplyConsole(before, "LG OLED C3").Success);
        Assert.AreEqual(Tv, endpoints.GetDefault(AudioRole.Multimedia));
    }

    [TestMethod]
    public void UnknownOrAmbiguousConsoleNameKeepsCurrentAudio()
    {
        var endpoints = new FakeEndpoints();
        endpoints.Outputs.Add(new(Tv, "1 - Sala TV (AMD High Definition Audio Device)"));
        endpoints.Outputs.Add(new("tv2-id", "3 - Sala TV (Realtek)"));
        var manager = new AudioProfileManager(endpoints, new MemoryStore());
        var before = manager.CaptureBeforeConsole();

        Assert.IsFalse(manager.ApplyConsole(before, null).Success);          // ad okunamadı
        Assert.IsFalse(manager.ApplyConsole(before, "  ").Success);
        Assert.IsFalse(manager.ApplyConsole(before, "Sala TV").Success);      // iki çıkış eşleşiyor
        Assert.IsFalse(manager.ApplyConsole(before, "Başka Ekran").Success);  // eşleşme yok
        Assert.AreEqual(0, endpoints.WriteCount);
        Assert.AreEqual(Monitor, endpoints.GetDefault(AudioRole.Multimedia));
    }
    private sealed class MemoryStore : IAudioDefaultsStore
    {
        public AudioDefaults? Value;
        public AudioDefaults? Load() => Value;
        public void Save(AudioDefaults value) => Value = value;
        public void Clear() => Value = null;
    }

    private sealed class FakeEndpoints : IAudioEndpoints
    {
        public List<AudioEndpoint> Outputs = [new(Monitor, "Example Monitor (AMD High Definition Audio Device)")];
        public string? ConsoleId = Monitor;
        public string? MultimediaId = Monitor;
        public int WriteCount;
        public IReadOnlyList<AudioEndpoint> ActiveOutputs() => Outputs;
        public string? GetDefault(AudioRole role) => role == AudioRole.Console ? ConsoleId : MultimediaId;
        public void SetDefault(string endpointId, AudioRole role)
        {
            WriteCount++;
            if (role == AudioRole.Console) ConsoleId = endpointId;
            else MultimediaId = endpointId;
        }
    }
}
