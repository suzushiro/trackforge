using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Threading.Tasks;

[assembly: AssemblyTitle("TrackForge")]
[assembly: AssemblyProduct("TrackForge")]

public class TrackForge
{
    Window window;
    DataGrid grid;
    CheckBox all;
    Button files,folder,clear,apply,batch,save;
    TextBlock count,info;
    ObservableCollection<Track> rows=new ObservableCollection<Track>();
    HashSet<string> paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool busy,selecting;
    T Find<T>(string name) where T:class {return window.FindName(name) as T;}

    [STAThread]
    public static void Main()
    {
        var app=new Application();
        var ui=new TrackForge();
        app.Run(ui.window);
    }
    public TrackForge()
    {
        using(var stream=typeof(TrackForge).Assembly.GetManifestResourceStream("Main.xaml"))
            window=(Window)XamlReader.Load(stream);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width);
        window.Height=Math.Min(window.Height,SystemParameters.WorkArea.Height);
        grid=Find<DataGrid>("List");
        all=(CheckBox)((StackPanel)grid.Columns.Last().Header).Children[0];
        files=Find<Button>("Files");
        folder=Find<Button>("Folder");
        clear=Find<Button>("Clear");
        apply=Find<Button>("Apply");
        batch=Find<Button>("Batch");
        count=Find<TextBlock>("Count");
        info=Find<TextBlock>("Info");
        save=Find<Button>("Save");
        save.Click+=delegate {SaveTags();};
        grid.ItemsSource=rows;
        files.Click+=delegate {
            var dialog=new Microsoft.Win32.OpenFileDialog{Multiselect=true,Title="ファイルを追加"};
            if(dialog.ShowDialog(window)==true) Import(dialog.FileNames);
        };
        folder.Click+=delegate {
            using(var dialog=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false,Description="フォルダを追加"})
                if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK) Import(new[]{dialog.SelectedPath});
        };
        window.Drop+=(s,e)=>{
            if(!busy && e.Data.GetDataPresent(DataFormats.FileDrop)) Import((string[])e.Data.GetData(DataFormats.FileDrop));
        };
        window.Closing+=(s,e)=>{e.Cancel=busy;};
        all.Click+=delegate {
            selecting=true;
            foreach(var row in rows.Where(t=>t.CanSelect)) row.Pick=all.IsChecked==true;
            selecting=false;
            Update();
        };
        clear.Click+=delegate {
            if(rows.Any(t=>t.Stem!=t.Draft || t.Dirty) && MessageBox.Show(window,"編集中の名前とタグを破棄して一覧をクリアしますか？","TrackForge",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
            rows.Clear();
            paths.Clear();
            info.Text="一覧をクリアしました。";
            Update();
        };
        apply.Click+=delegate {
            var edits=rows.Where(t=>t.Draft!=t.Stem).ToList();
            try {
                Track.Rename(edits);
                selecting=true;
                foreach(var row in rows) row.RefreshOutput();
                selecting=false;
                paths=new HashSet<string>(rows.Select(t=>t.FilePath),StringComparer.OrdinalIgnoreCase);
                grid.Items.Refresh();
                info.Text=edits.Count+" 件の名前を変更しました。";
                Update();
            } catch(Exception ex){MessageBox.Show(window,ex.Message,"名前の変更");}
        };
        batch.Click+=delegate {ConvertRows(rows.Where(t=>t.Pick).ToList());};
        Update();
    }
    async void SaveTags()
    {
        var edits=rows.Where(t=>t.Dirty).ToList();
        Lock(true);
        info.Text="タグを保存中…";
        var errors=new List<string>();
        await Task.Run(()=>Track.Tags(edits,true,errors));
        grid.Items.Refresh();
        Report("タグを保存しました  "+edits.Count(t=>!t.Dirty)+" 件",errors);
    }
    void Update()
    {
        int candidates=rows.Count(t=>t.CanSelect);
        int picked=rows.Count(t=>t.Pick);
        int changed=rows.Count(t=>t.Draft!=t.Stem);
        count.Text=rows.Count+" 件     /     変換可能 "+candidates+" 件     /     選択中 "+picked+" 件";
        all.Visibility=candidates>0 ? Visibility.Visible : Visibility.Collapsed;
        all.IsChecked=candidates>0 && candidates==picked;
        clear.IsEnabled=rows.Count>0;
        apply.Content="名前の変更を適用  ("+changed+")";
        apply.IsEnabled=changed>0;
        int dirty=rows.Count(t=>t.Dirty);
        save.Content="タグを保存  ("+dirty+")";
        save.IsEnabled=dirty>0;
        batch.Content="WAV に変換  ("+picked+")";
        batch.IsEnabled=picked>0;
        Find<StackPanel>("Empty").Visibility=rows.Count==0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void Add(Track row)
    {
        if(!paths.Add(row.FilePath)) return;
        row.PropertyChanged+=delegate {if(!selecting && !busy) Update();};
        rows.Add(row);
    }
    void Lock(bool value)
    {
        busy=value;
        Find<Grid>("Root").IsEnabled=!value;
        if(!value) Update();
    }
    static void Scan(string path,List<Track> result,List<string> errors)
    {
        try {
            if(!Directory.Exists(path))
            {
                if(File.Exists(path)) result.Add(new Track(path));
                else errors.Add(path);
                return;
            }
            foreach(var file in Directory.EnumerateFiles(path)) result.Add(new Track(file));
            foreach(var dir in Directory.EnumerateDirectories(path))
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0) Scan(dir,result,errors);
        } catch(Exception ex){errors.Add(ex.Message);}
    }
    void Report(string message,List<string> errors)
    {
        Lock(false);
        info.Text=message;
        if(errors.Count>0) MessageBox.Show(window,String.Join("\n",errors.Take(8)),"処理できなかった項目  "+errors.Count+" 件");
    }
    async void Import(string[] items)
    {
        Lock(true);
        info.Text="読み込み中…";
        int before=rows.Count;
        var result=new List<Track>();
        var errors=new List<string>();
        await Task.Run(()=>{
            foreach(var item in items) Scan(item,result,errors);
            Track.Tags(result,false,errors);
            foreach(var row in result) row.RefreshOutput();
        });
        foreach(var row in result) Add(row);
        Report((rows.Count-before)+" 件追加しました。名前とタグはそれぞれのボタンで確定します。変換には保存済みの内容を使います。",errors);
    }
    async void ConvertRows(List<Track> items)
    {
        Lock(true);
        var outputs=new List<Track>();
        int index=0;
        var errors=new List<string>();
        foreach(var row in items)
        {
            info.Text="変換中  "+(++index)+" / "+items.Count+"    "+row.Name;
            row.StartConversion();
            try {
                string output=await Task.Run(()=>row.ConvertWave());
                outputs.Add(new Track(output){Status="変換済み"});
                row.RefreshOutput();
            } catch(Exception ex){
                row.RefreshOutput(ex.Message);
                errors.Add(row.Name+"  "+ex.Message);
            }
        }
        info.Text="一覧を更新中…";
        await Task.Run(()=>Track.Tags(outputs,false,errors));
        foreach(var output in outputs)
        {
            if(paths.Contains(output.FilePath))
            {
                var previous=rows.First(t=>String.Equals(t.FilePath,output.FilePath,StringComparison.OrdinalIgnoreCase));
                if(previous.Dirty || previous.Draft!=previous.Stem) continue;
                rows.Remove(previous);
                paths.Remove(previous.FilePath);
            }
            Add(output);
        }
        grid.Items.Refresh();
        if(outputs.Count>0 && rows.Contains(outputs[0])) grid.ScrollIntoView(outputs[0]);
        Report("変換完了  "+outputs.Count+" 件    /    スキップ・失敗  "+(items.Count-outputs.Count)+" 件",errors);
    }
}
