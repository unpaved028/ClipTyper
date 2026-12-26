using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>A settings file that is in use, damaged, empty or write-protected.</summary>
    [Collection("SettingsState")]
    public sealed class SettingsFileTest : IDisposable
    {
        private const string Stored = "{\"KeystrokeDelayMs\":40,\"AutoStartEnabled\":false}";

        private readonly AppSettings _before = SettingsManager.Current.Clone();
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "ClipTyper_Test_" + Guid.NewGuid().ToString("N"));
        private readonly string _file;

        public SettingsFileTest()
        {
            Directory.CreateDirectory(_folder);
            _file = Path.Combine(_folder, "settings.json");
            SettingsManager.SetSettingsFileForTesting(_file);
        }

        public void Dispose()
        {
            File.WriteAllText(_file, "{}");
            SettingsManager.Load(); // the problems from here are over for the other tests
            SettingsManager.SetSettingsFileForTesting(null);
            SettingsManager.Current.CopyFrom(_before);
            Directory.Delete(_folder, recursive: true);
        }

        private FileStream OpenLikeAnotherProgram() => new(_file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        private string[] FileNames() => Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)).Order().ToArray();

        [Fact]
        public void FileInUseForAMoment_IsReadAfterwards()
        {
            File.WriteAllText(_file, Stored);
            var otherProgram = OpenLikeAnotherProgram();
            using var release = new System.Threading.Timer(_ => otherProgram.Dispose(), null, 300, Timeout.Infinite);

            Assert.Equal(40, SettingsManager.Load().KeystrokeDelayMs);
            Assert.Equal(SettingsProblem.None, SettingsManager.Problem);
        }

        [Fact]
        public void FileThatCannotBeRead_IsNotOverwrittenByDefaults()
        {
            File.WriteAllText(_file, Stored);
            using (OpenLikeAnotherProgram())
            {
                Assert.Equal(new AppSettings().KeystrokeDelayMs, SettingsManager.Load().KeystrokeDelayMs);
            }
            Assert.Equal(SettingsProblem.Unreadable, SettingsManager.Problem);
            Assert.False(SettingsManager.IsFirstRun);

            SettingsManager.Current.OverlayX = 700; // the overlay is moved, for example
            SettingsManager.Save();

            Assert.Equal(Stored, File.ReadAllText(_file));
            Assert.Equal(new[] { "settings.json" }, FileNames());
        }

        [Fact]
        public void FileThatCannotBeRead_IsReplacedByTheSettingsDialog_ButKeptAsACopy()
        {
            File.WriteAllText(_file, Stored);
            using (OpenLikeAnotherProgram())
            {
                SettingsManager.Load();
                Assert.False(SettingsManager.ReplaceDialogFields(new AppSettings { KeystrokeDelayMs = 60 }, out string error));
                Assert.NotEmpty(error);
            }

            Assert.True(SettingsManager.ReplaceDialogFields(new AppSettings { KeystrokeDelayMs = 70 }, out _));
            Assert.Equal(Stored, File.ReadAllText(SettingsManager.BackupFile));

            SettingsManager.Current.OverlayX = 700;
            SettingsManager.Save(); // stored again from now on

            var loaded = SettingsManager.Load();
            Assert.Equal(70, loaded.KeystrokeDelayMs);
            Assert.Equal(700, loaded.OverlayX);
            Assert.Equal(new[] { "settings.json", "settings.json.bak" }, FileNames());
        }

        [Theory]
        [InlineData("")]                               // after a power failure
        [InlineData("\0\0\0\0")]
        [InlineData("{\"KeystrokeDelayMs\":40,")]
        [InlineData("{\"KeystrokeDelayMs\":\"fast\"}")]
        [InlineData("null")]
        [InlineData("[]")]
        public void DamagedFile_IsReplacedByDefaults_ButKeptAsACopy(string content)
        {
            File.WriteAllText(_file, content);

            Assert.Equal(new AppSettings().KeystrokeDelayMs, SettingsManager.Load().KeystrokeDelayMs);

            Assert.Equal(SettingsProblem.Damaged, SettingsManager.Problem);
            Assert.False(SettingsManager.IsFirstRun);
            Assert.Equal(content, File.ReadAllText(SettingsManager.BackupFile));

            SettingsManager.Load();
            Assert.Equal(SettingsProblem.None, SettingsManager.Problem);
        }

        [Fact]
        public void EmptySettings_AreAFirstStart()
        {
            File.WriteAllText(_file, "{}"); // Scoop creates the file this way

            SettingsManager.Load();

            Assert.True(SettingsManager.IsFirstRun);
            Assert.Equal(SettingsProblem.None, SettingsManager.Problem);
        }

        [Fact]
        public void WriteProtectedFile_IsReported_AndNothingIsLeftBehind()
        {
            File.WriteAllText(_file, Stored);
            File.SetAttributes(_file, FileAttributes.ReadOnly);
            try
            {
                SettingsManager.Load();

                Assert.False(SettingsManager.ReplaceDialogFields(new AppSettings { KeystrokeDelayMs = 60 }, out string error));

                Assert.NotEmpty(error);
                Assert.Equal(60, SettingsManager.Current.KeystrokeDelayMs); // applies until ClipTyper ends
                Assert.Equal(Stored, File.ReadAllText(_file));
                Assert.Equal(new[] { "settings.json" }, FileNames());
            }
            finally
            {
                File.SetAttributes(_file, FileAttributes.Normal);
            }
        }
    }
}
