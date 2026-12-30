using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.ComponentModel;
using System.Text;

public partial class Track : INotifyPropertyChanged
{
    public string FilePath {get; private set;}
    public string Name {get {return Path.GetFileName(FilePath);}}
    public string DirectoryName {get {return Path.GetDirectoryName(FilePath);}}
    public string Stem {get {return Path.GetFileNameWithoutExtension(Name);}}
    public string Format {get; private set;}
    public string Status {get; set;}
    public string OutputPath {get{return Path.Combine(DirectoryName,Stem+"_16bit44100khz.wav");}}
    public bool HasOutput {get;private set;}
    public bool CanSelect {get{return Eligible && !HasOutput;}}
    public string ConversionState
    {
        get
        {
            if(HasOutput) return "出力あり";
            if(converting) return "変換中";
            if(failure!=null) return "変換失敗";
            if(Pick) return "選択中";
            if(Eligible) return "変換可能";
            return Status;
        }
    }
    public string Hint {get{return failure ?? (HasOutput ? OutputPath : Detail);}}
    bool converting;
    string failure;
    public void StartConversion()
    {
        converting=true;
        failure=null;
        Notify("ConversionState");
    }
    public void RefreshOutput(string error=null)
    {
        converting=false;
        failure=error;
        HasOutput=Eligible && File.Exists(OutputPath);
        if(HasOutput || error!=null) Pick=false;
        Notify("CanSelect");
        Notify("ConversionState");
        Notify("Hint");
    }
    public string Detail {get; set;}
    public bool Eligible {get; private set;}
    public event PropertyChangedEventHandler PropertyChanged;
    string draft;
    bool pick;
    public string Draft {get {return draft;} set {draft=value; Notify("Draft");}}
    public bool Pick
    {
        get {return pick;}
        set
        {
            if(value && !CanSelect) return;
            if(value) failure=null;
            pick=value;
            Notify("Pick");
            Notify("ConversionState");
            Notify("Hint");
        }
    }
    void Notify(string property)
    {
        if(PropertyChanged!=null) PropertyChanged(this,new PropertyChangedEventArgs(property));
    }
    public Track(string path)
    {
        FilePath=Path.GetFullPath(path);
        draft=Stem;
        Format="—";
        Status="対象外";
        if(!String.Equals(Path.GetExtension(path),".wav",StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using(var reader=new BinaryReader(File.OpenRead(path)))
            {
                var stream=reader.BaseStream;
                string id=Encoding.ASCII.GetString(reader.ReadBytes(4));
                reader.ReadUInt32();
                if((id!="RIFF" && id!="RF64" && id!="BW64") || reader.ReadUInt32()!=0x45564157) throw new InvalidDataException();
                while(stream.Position+8<=stream.Length)
                {
                    uint chunk=reader.ReadUInt32();
                    long size=reader.ReadUInt32();
                    if(stream.Position+size>stream.Length) break;
                    if(chunk==0x20746d66 && size>=16)
                    {
                        int codec=reader.ReadUInt16();
                        reader.ReadUInt16();
                        uint hz=reader.ReadUInt32();
                        reader.ReadUInt32();
                        reader.ReadUInt16();
                        int bits=reader.ReadUInt16();
                        if(codec==65534 && size>=40)
                        {
                            reader.ReadUInt16();
                            int valid=reader.ReadUInt16();
                            if(valid>0 && valid<=bits) bits=valid;
                        }
                        if(hz==0 || bits==0) break;
                        Format="WAV  "+bits+" bit / "+(hz/1000.0).ToString("0.###")+" kHz";
                        Eligible=bits>16 || hz>44100;
                        Status=Eligible ? "変換可能" : "変換不要";
                        if(bits==16 && hz==44100 && Stem.EndsWith("_16bit44100khz",StringComparison.OrdinalIgnoreCase))
                            Status="変換済み";
                        return;
                    }
                    stream.Position+=size+(size%2);
                }
                throw new InvalidDataException("WAV 形式を確認できません。");
            }
        }
        catch(Exception ex){Status="読込失敗";Detail=ex.Message;}
    }

    public static void Rename(List<Track> rows)
    {
        var comparer=StringComparer.OrdinalIgnoreCase;
        var sources=new HashSet<string>(rows.Select(t=>t.FilePath),comparer);
        var targets=new HashSet<string>(comparer);
        var plans=new List<Tuple<Track,string,string>>();
        foreach(var row in rows)
        {
            string name=row.Draft;
            if(String.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                name.EndsWith(".") || name.EndsWith(" ") ||
                Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(?:\.|$)",RegexOptions.IgnoreCase))
                throw new IOException(row.Name+" の変更後の名前が無効です。");
            string target=Path.Combine(row.DirectoryName,name+Path.GetExtension(row.Name));
            if(!File.Exists(row.FilePath)) throw new IOException("元ファイルが見つかりません。 "+row.FilePath);
            if(!targets.Add(target) || Directory.Exists(target) || (File.Exists(target) && !sources.Contains(target)))
                throw new IOException("名前が重複しています。 "+target);
            plans.Add(Tuple.Create(row,Path.Combine(row.DirectoryName,Guid.NewGuid()+".tmp"),target));
        }
        // Stage all names first so swaps and case-only changes also work.
        var undo=new Stack<Tuple<string,string>>();
        try
        {
            foreach(var plan in plans)
            {
                File.Move(plan.Item1.FilePath,plan.Item2);
                undo.Push(Tuple.Create(plan.Item2,plan.Item1.FilePath));
            }
            foreach(var plan in plans)
            {
                File.Move(plan.Item2,plan.Item3);
                undo.Push(Tuple.Create(plan.Item3,plan.Item2));
            }
        }
        catch(Exception ex)
        {
            var errors=new List<string>{ex.Message};
            foreach(var move in undo)
                try {File.Move(move.Item1,move.Item2);}
                catch(Exception e){errors.Add("復元失敗 "+move.Item1+" → "+move.Item2+" "+e.Message);}
            throw new IOException(String.Join("\n",errors));
        }
        foreach(var plan in plans)
        {
            plan.Item1.FilePath=plan.Item3;
            plan.Item1.draft=plan.Item1.Stem;
        }
    }

    public string ConvertWave()
    {
        if(!Eligible || (Extension==".wav" && !new Track(FilePath).Eligible)) throw new IOException("変換対象を確認できません。");
        string dest=OutputPath;
        if(File.Exists(dest)) throw new IOException("同名のファイルがあります。 "+dest);
        string temp=Path.Combine(DirectoryName,Guid.NewGuid()+".tmp");
        string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WinGet\Links\ffmpeg.exe");
        if(!File.Exists(exe)) exe=Environment.GetEnvironmentVariable("PATH").Split(';')
            .Select(p=>Path.Combine(p.Trim('"'),"ffmpeg.exe")).FirstOrDefault(p=>Path.IsPathRooted(p) && File.Exists(p));
        if(exe==null) throw new IOException("FFmpeg が見つかりません。");
        var start=new ProcessStartInfo(exe,"-nostdin -v error -xerror -n -i \""+FilePath+
            "\" -map 0:a:0 -map_metadata 0 -af aresample=44100:osf=s16:dither_method=triangular -c:a pcm_s16le -f wav \""+temp+"\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8};
        try
        {
            using(var process=Process.Start(start))
            {
                string error=process.StandardError.ReadToEnd();
                process.WaitForExit();
                if(process.ExitCode!=0) throw new IOException("変換失敗 "+error);
            }
            File.Move(temp,dest);
            return dest;
        }
        finally {if(File.Exists(temp)) File.Delete(temp);}
    }
}
