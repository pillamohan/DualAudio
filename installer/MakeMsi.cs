using System;
using System.IO;
using System.Runtime.InteropServices;

// Build-time only. Produces a per-user MSI with standard Windows Installer
// actions and an embedded cabinet. No custom actions or external downloads.
class MakeMsi
{
    static dynamic installer, db;
    static void Sql(string sql)
    {
        dynamic view=db.OpenView(sql);
        try {view.Execute();} catch {Console.Error.WriteLine(sql);throw;}
        finally {view.Close();Marshal.ReleaseComObject(view);}
    }

    static void Table(string name,string schema,params string[] rows)
    {
        string fields="";
        foreach(string column in schema.Split(','))
        {
            int n=column.IndexOf(' ');
            fields+=(fields==""?"":",")+"`"+column.Substring(0,n)+"`"+column.Substring(n);
        }
        string pk=name=="FeatureComponents"?"`Feature_`,`Component_`":"`"+schema.Split(' ')[0]+"`";
        Sql("CREATE TABLE `"+name+"` ("+fields+" PRIMARY KEY "+pk+")");
        foreach(string row in rows) Add(name,schema,row);
    }
    static void Add(string table,string schema,string row)
    {
        var vals=row.Split('|');
        var columns=schema.Split(',');
        string fields="", values="";
        for(int i=0;i<vals.Length;i++)
        {
            if(vals[i]=="") continue;
            var col=columns[i].Split(' ');
            fields+=(fields==""?"":",")+"`"+col[0]+"`";
            values+=(values==""?"":",")+(col[1]=="SHORT"||col[1]=="LONG"?vals[i]:"'"+vals[i]+"'");
        }
        Sql("INSERT INTO `"+table+"` ("+fields+") VALUES ("+values+")");
    }

    static int Main()
    {
        try
        {
            string target=Path.GetFullPath("dist/DualAudio-x64.msi");
            installer=Activator.CreateInstance(Type.GetTypeFromProgID("WindowsInstaller.Installer"));
            db=installer.OpenDatabase(target,3);
            dynamic summary=db.SummaryInformation[20];
            summary.Property[2]="Installation Database";
            summary.Property[3]="DualAudio";
            summary.Property[4]="DualAudio";
            summary.Property[7]="x64;1033";
            summary.Property[9]=Guid.NewGuid().ToString("B").ToUpperInvariant();
            summary.Property[14]=500;
            summary.Property[15]=10; // compressed, no elevated privileges required
            summary.Property[18]="DualAudio build";
            summary.Persist();
            Marshal.ReleaseComObject(summary);
            Table("Property","Property CHAR(72) NOT NULL,Value CHAR(0) NOT NULL LOCALIZABLE",
                "ProductCode|{AC2B0E11-D234-47F4-B85C-9C072A04335B}","UpgradeCode|{E4360628-1191-4306-B786-B842246F4908}",
                "ProductName|DualAudio","ProductVersion|2.0.0","Manufacturer|DualAudio","ProductLanguage|1033",
                "INSTALLLEVEL|1","ARPNOMODIFY|1","ARPNOREPAIR|1","SecureCustomProperties|PREVIOUSDUALAUDIO;NEWERDUALAUDIO");
            // Keep the v1 UpgradeCode. Only remove older versions of this per-user package.
            Sql("CREATE TABLE `Upgrade` (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), "+
                "`Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL "+
                "PRIMARY KEY `UpgradeCode`,`VersionMin`,`VersionMax`,`Language`,`Attributes`)");
            Sql("INSERT INTO `Upgrade` (`UpgradeCode`,`VersionMax`,`Attributes`,`ActionProperty`) VALUES "+
                "('{E4360628-1191-4306-B786-B842246F4908}','2.0.0',0,'PREVIOUSDUALAUDIO')");
            Sql("INSERT INTO `Upgrade` (`UpgradeCode`,`VersionMin`,`Attributes`,`ActionProperty`) VALUES "+
                "('{E4360628-1191-4306-B786-B842246F4908}','2.0.0',2,'NEWERDUALAUDIO')");
            Table("LaunchCondition","Condition CHAR(255) NOT NULL,Description CHAR(255) NOT NULL LOCALIZABLE",
                "Installed OR NOT NEWERDUALAUDIO|A newer version of DualAudio is already installed.");
            Table("Directory","Directory CHAR(72) NOT NULL,Directory_Parent CHAR(72),DefaultDir CHAR(255) NOT NULL LOCALIZABLE",
                "TARGETDIR||SourceDir","LocalAppDataFolder|TARGETDIR|.","UserApps|LocalAppDataFolder|Programs",
                "APPDIR|UserApps|DUALAU~1","ProgramMenuFolder|TARGETDIR|.");
            Sql("UPDATE `Directory` SET `DefaultDir`='DUALAU~1|DualAudio' WHERE `Directory`='APPDIR'");
            Table("Component","Component CHAR(72) NOT NULL,ComponentId CHAR(38),Directory_ CHAR(72) NOT NULL,Attributes SHORT NOT NULL,Condition CHAR(255),KeyPath CHAR(72)",
                "App|{B35171C4-8A9E-42D8-AF14-FE448DBED825}|APPDIR|260||Installed");
            Table("Registry","Registry CHAR(72) NOT NULL,Root SHORT NOT NULL,Key CHAR(255) NOT NULL LOCALIZABLE,Name CHAR(255) LOCALIZABLE,Value CHAR(0) LOCALIZABLE,Component_ CHAR(72) NOT NULL",
                @"Installed|1|Software\DualAudio|InstallLocation|[APPDIR]|App");
            Table("Feature","Feature CHAR(38) NOT NULL,Feature_Parent CHAR(38),Title CHAR(64) LOCALIZABLE,Description CHAR(255) LOCALIZABLE,Display SHORT,Level SHORT NOT NULL,Directory_ CHAR(72),Attributes SHORT NOT NULL",
                "Main||DualAudio|Audio routing|1|1|APPDIR|0");
            Table("FeatureComponents","Feature_ CHAR(38) NOT NULL,Component_ CHAR(72) NOT NULL","Main|App");
            Table("File","File CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) NOT NULL LOCALIZABLE,FileSize LONG NOT NULL,Version CHAR(72),Language CHAR(20),Attributes SHORT,Sequence SHORT NOT NULL",
                "DualAudio.exe|App|DUALAU~1.EXE|"+new FileInfo("build/Release/DualAudio.exe").Length+"|2.0.0.0||16896|1");
            Sql("UPDATE `File` SET `FileName`='DUALAU~1.EXE|DualAudio.exe' WHERE `File`='DualAudio.exe'");
            Table("Shortcut","Shortcut CHAR(72) NOT NULL,Directory_ CHAR(72) NOT NULL,Name CHAR(128) NOT NULL LOCALIZABLE,Component_ CHAR(72) NOT NULL,Target CHAR(72) NOT NULL,Arguments CHAR(255),Description CHAR(255) LOCALIZABLE,Hotkey SHORT,Icon_ CHAR(72),IconIndex SHORT,ShowCmd SHORT,WkDir CHAR(72)",
                "DualAudioLink|ProgramMenuFolder|DUALAU~1|App|[#DualAudio.exe]||DualAudio||||1|APPDIR");
            Sql("UPDATE `Shortcut` SET `Name`='DUALAU~1|DualAudio' WHERE `Shortcut`='DualAudioLink'");
            Table("Media","DiskId SHORT NOT NULL,LastSequence SHORT NOT NULL,DiskPrompt CHAR(64) LOCALIZABLE,Cabinet CHAR(255),VolumeLabel CHAR(32),Source CHAR(72)",
                "1|1||#DualAudio.cab");
            const string sequence="Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT";
            Table("AdminUISequence",sequence,"CostInitialize||800","FileCost||900","CostFinalize||1000","ExecuteAction||1300");
            Table("AdminExecuteSequence",sequence,"CostInitialize||800","FileCost||900","CostFinalize||1000",
                "InstallValidate||1400","InstallInitialize||1500","InstallAdminPackage||3900","InstallFiles||4000","InstallFinalize||6600");
            Table("InstallUISequence",sequence,"FindRelatedProducts||25","LaunchConditions||100","CostInitialize||800","FileCost||900","CostFinalize||1000","ExecuteAction||1300");
            Table("InstallExecuteSequence",sequence,"FindRelatedProducts||25","LaunchConditions||100","CostInitialize||800","FileCost||900","CostFinalize||1000",
                "InstallValidate||1400","InstallInitialize||1500","RemoveExistingProducts|PREVIOUSDUALAUDIO|1550","ProcessComponents||1600","UnpublishFeatures||1800",
                "RemoveRegistryValues||2600","RemoveShortcuts||3200","RemoveFiles||3500","RemoveFolders||3600",
                "InstallFiles||4000","CreateShortcuts||4500","WriteRegistryValues||5000","RegisterUser||6000",
                "RegisterProduct||6100","PublishFeatures||6300","PublishProduct||6400","InstallFinalize||6600");
            dynamic insert=db.OpenView("INSERT INTO `_Streams` (`Name`,`Data`) VALUES ('DualAudio.cab', ?)");
            dynamic record=installer.CreateRecord(1);
            record.SetStream(1,Path.GetFullPath("build/DualAudio.cab"));
            insert.Execute(record);
            insert.Close();
            db.Commit();
            Console.WriteLine("Built "+target);
            return 0;
        }
        catch(Exception e)
        {
            Console.Error.WriteLine(e);
            if(installer!=null) {dynamic record=installer.LastErrorRecord();if(record!=null) Console.Error.WriteLine(record.FormatText);} 
            return 1;
        }
    }
}