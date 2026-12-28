using System;
using System.IO;
using System.Xml.Serialization;
using Microsoft.Win32;
using DualAudio.Audio;

namespace DualAudio
{
    public class Settings
    {
        public bool Tray=true, Reconnect=true, Remember=true, Drift=true, Align=true, Debug, Link;
        public int Buffer=70, Rate;
        public bool Pcm;
        public string Source="", SourceName="";
        public string[] Id = {"","",""}, Name = {"","",""};
        public int[] Volume = {75,75,75}, Delay = {0,0,0};

        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "DualAudio");
        static readonly string FilePath = Path.Combine(Folder, "settings.xml");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Settings));
        public static Settings Load()
        {
            try
            {
                using (var file = File.OpenRead(FilePath))
                {
                    return Read(file);
                }
            }
            catch (Exception) { return new Settings(); }
        }
        // Preserve the two slots in v1 files, including per-output gain and delay.
        static T[] Expand<T>(T[] saved, T[] defaults)
        {
            if (saved != null) Array.Copy(saved, defaults, Math.Min(saved.Length, defaults.Length));
            return defaults;
        }
        internal static Settings Read(Stream stream)
        {
            var s = (Settings)Serializer.Deserialize(stream);
            var defaults = new Settings();
            s.Id = Expand(s.Id, defaults.Id);
            s.Name = Expand(s.Name, defaults.Name);
            s.Delay = Expand(s.Delay, defaults.Delay);
            s.Volume = Expand(s.Volume, defaults.Volume);
            if (s.Buffer!=45 && s.Buffer!=70 && s.Buffer!=110 && s.Buffer!=160) s.Buffer=70;
            if (s.Rate!=44100 && s.Rate!=48000) s.Rate=0;
            s.Source = s.Source ?? "";
            s.SourceName = s.SourceName ?? "";
            for (int i=0; i<Plan.MaxOutputs; i++)
            {
                if (String.IsNullOrEmpty(s.Id[i]) || Array.IndexOf(s.Id,s.Id[i]) != i)
                    s.Id[i] = s.Name[i] = "";
                s.Delay[i]=Math.Max(0,Math.Min(500,s.Delay[i]));
                s.Volume[i]=Math.Max(0,Math.Min(100,s.Volume[i]));
            }
            return s;
        }
        internal void Write(Stream stream)
        {
            var snapshot=(Settings)MemberwiseClone();
            if (!Remember)
            {
                snapshot.Source = snapshot.SourceName = "";
                snapshot.Id = new string[Plan.MaxOutputs];
                snapshot.Name = new string[Plan.MaxOutputs];
            }
            Serializer.Serialize(stream, snapshot);
        }
        public void Save()
        {
            Directory.CreateDirectory(Folder);
            string temp=FilePath+".tmp";
            using (var f=File.Create(temp)) Write(f);
            if (File.Exists(FilePath)) File.Replace(temp,FilePath,null);
            else File.Move(temp,FilePath);
        }
        public static bool Startup
        {
            get
            {
                try { using(var key=Registry.CurrentUser.OpenSubKey(RunKey)) return key!=null && key.GetValue("DualAudio")!=null; }
                catch (System.Security.SecurityException) {return false;}
                catch (UnauthorizedAccessException) {return false;}
            }
            set
            {
                using (var key=Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue("DualAudio","\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --tray");
                    else key.DeleteValue("DualAudio",false);
                }
            }
        }
        public void Log(string message)
        {
            if (!Debug) return;
            try
            {
                Directory.CreateDirectory(Folder);
                var path=Path.Combine(Folder,"diagnostics.log");
                if (File.Exists(path) && new FileInfo(path).Length>1048576) File.Delete(path);
                File.AppendAllText(path,DateTime.Now.ToString("s")+" "+message+Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}