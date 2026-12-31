using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

partial class Pet
{
    class UpdateMock : HttpMessageHandler
    {
        public string Feed;
        public byte[] File;
        public bool Offline;
        public Uri Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            Last = req.RequestUri;
            if (Offline)
                throw new HttpRequestException("offline");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = req.RequestUri.AbsolutePath.EndsWith(".json") ? new StringContent(Feed) : (HttpContent)new ByteArrayContent(File) });
        }
    }
    async Task updateTests()
    {
        var web = new UpdateMock { File = new byte[300000] };
        new Random(1).NextBytes(web.File);
        string hash;
        using (var sha = SHA256.Create())
            hash = BitConverter.ToString(sha.ComputeHash(web.File)).Replace("-", "");
        Func<string, string, string> feed = (version, sum) => "{\"versions\":[{\"version\":\"" + version + "\",\"date\":\"2027-01-05\",\"size\":300000,\"sha256\":\"" + sum + "\",\"new\":[\"Hal baru\"],\"fixed\":[\"Hal lama\"]}]}";
        Release.TestHandler = web;
        string started = "";
        installer = file => started = file;
        chat.Close();

        Verify(Release.Embedded()[0].Version == Release.Current && Release.Embedded()[0].New.Length > 0, "own release notes match the version");
        Verify(Release.Parse(feed("99.10", hash))[0].Version > Release.Parse(feed("99.9", hash))[0].Version && Release.Say(Release.Parse(feed("5.3.0", hash))[0].Version) == "5.3", "version order");
        web.Feed = feed(Release.Say(Release.Current), hash);
        await findUpdate();
        Verify(fresh == null && checkedAt != default(DateTime) && infoItem.Text == "Bamboo Info", "same version is not an update");
        web.Feed = feed("99.1", "");
        await findUpdate();
        Verify(fresh == null, "update without a checksum is ignored");
        web.Feed = feed("../jahat", hash);
        await findUpdate();
        Verify(fresh == null && updateNote != "", "bad version number is refused");
        web.Offline = true;
        await findUpdate();
        Verify(updateNote.Contains("internet"), "offline check");
        web.Offline = false;

        web.Feed = feed("99.1", hash);
        await findUpdate();
        Verify(fresh != null && infoItem.Text.Contains("99.1") && releases.Count == 1 + Release.Embedded().Count, "new version found");
        mood = "tenang";
        quiet = true;
        announced = "";
        checkUpdates();
        Verify(announced == "", "focus mode is not interrupted");
        quiet = false;
        busy = talking = false;
        bubble.Hide();
        checkUpdates();
        Verify(announced == "99.1" && bubble.IsVisible && bubble.message.Contains("99.1"), "panda announces the update");
        bubbleClick();
        Verify(info != null && info.IsVisible && !bubble.IsVisible, "announcement opens Bamboo Info");
        await Task.Delay(600);
        Verify(ownMemory() > 1 << 20 && folderSize(programFolder) > 1 << 20, "memory and size");

        web.File[5]++;
        installUpdate();
        for (int i = 0; i < 100 && installing; i++)
            await Task.Delay(30);
        Verify(started == "" && updateNote.Contains("tidak cocok") && Directory.GetFiles(updateFolder).Length == 0, "altered installer is not run");
        web.File[5]--;
        installUpdate();
        for (int i = 0; i < 100 && started == ""; i++)
            await Task.Delay(30);
        Verify(started.EndsWith("Bamboo-Setup-99.1.exe") && File.ReadAllBytes(started).SequenceEqual(web.File), "installer downloaded and started");
        Verify(web.Last.ToString() == "https://github.com/agnanzakariya/bamboo-ai-personal-assistant/releases/download/v99.1/Bamboo-Setup.exe", "download address");
        info.Close();
        Verify(info == null, "Bamboo Info closes");
        File.Delete(started);
        installing = false;
        fresh = null;
        installer = runInstaller;
        Release.TestHandler = null;
        openChat();
    }
}
