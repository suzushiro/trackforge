using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public partial class Track
{
    string artist="", title="", album="";
    string savedArtist="", savedTitle="", savedAlbum="";
    public string Artist {get{return artist;} set{artist=value; Notify("Artist");}}
    public string Title {get{return title;} set{title=value; Notify("Title");}}
    public string Album {get{return album;} set{album=value; Notify("Album");}}
    public bool Dirty {get{return artist!=savedArtist || title!=savedTitle || album!=savedAlbum;}}
    public bool Editable {get;private set;}
    public string Extension {get{return Path.GetExtension(Name).ToLowerInvariant();}}

    public static void Tags(List<Track> tracks, bool save, List<string> errors)
    {
        if(tracks.Count==0) return;
        var json=new JavaScriptSerializer();
        string script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TrackForgeTags.pyz");
        var start=new ProcessStartInfo("python.exe","-I -B \""+script+"\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
        try
        {
            using(var worker=Process.Start(start))
            using(var input=new StreamWriter(worker.StandardInput.BaseStream,new UTF8Encoding(false)))
            {
                foreach(var track in tracks)
                {
                    if(!RegexAudio.IsMatch(track.Extension)) continue;
                    var changes=new Dictionary<string,string>();
                    if(save)
                    {
                        if(track.artist!=track.savedArtist) changes["artist"]=track.artist;
                        if(track.title!=track.savedTitle) changes["title"]=track.title;
                        if(track.album!=track.savedAlbum) changes["album"]=track.album;
                    }
                    input.WriteLine(json.Serialize(new {path=track.FilePath,changes}));
                    input.Flush();
                    string line=worker.StandardOutput.ReadLine();
                    if(line==null) throw new IOException("TrackForgeTags.pyz と Python の起動を確認してください。");
                    var data=json.Deserialize<Dictionary<string,string>>(line);
                    if(data.ContainsKey("error"))
                    {
                        track.Detail=data["error"];
                        if(save) errors.Add(track.Name+"  "+track.Detail);
                        else track.Status="タグ読込失敗";
                        continue;
                    }
                    track.Editable=true;
                    track.savedArtist=track.artist=data.ContainsKey("artist") ? data["artist"] : "";
                    track.savedTitle=track.title=data.ContainsKey("title") ? data["title"] : "";
                    track.savedAlbum=track.album=data.ContainsKey("album") ? data["album"] : "";
                    if(track.Extension!=".wav")
                    {
                        string bits=track.Extension==".flac" ? data["bits"]+" bit / " : "";
                        track.Format=track.Extension.Substring(1).ToUpperInvariant()+"  "+bits+
                            (Double.Parse(data["rate"],System.Globalization.CultureInfo.InvariantCulture)/1000).ToString("0.###")+" kHz";
                        track.Eligible=track.Extension!=".mp3";
                        track.Status=track.Eligible ? "変換可" : "対象外";
                    }
                }
            }
        }
        catch(Exception ex){errors.Add("タグ処理  "+ex.Message);}
    }
    static readonly System.Text.RegularExpressions.Regex RegexAudio=
        new System.Text.RegularExpressions.Regex(@"^\.(wav|flac|aac|m4a|mp3)$");
}
