using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Xml;
using System.Xml.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

[assembly: AssemblyTitle("CertGenLite")]
[assembly: AssemblyVersion("1.0.0.0")]
namespace CertGenLite
{
    partial class Editor
    {
        public Window win;
        readonly EditorCanvas board=new EditorCanvas();
        Layout layout;
        Table table;
        Page paper;
        ListBox list;
        bool updating,dirty,busy;
        double zoom=1;
        string project="";
        CancellationTokenSource cancellation;
        readonly List<TextBlock> labels=new List<TextBlock>(),values=new List<TextBlock>();
        T Control<T>(string name) where T:FrameworkElement {return (T)win.FindName(name);}
        TextBox Box(string id){return Control<TextBox>(id);}
        Button Btn(string id){return Control<Button>(id);}
        ComboBox Combo(string id){return Control<ComboBox>(id);}
        TextBlock Label(string id){return Control<TextBlock>(id);}
        ToggleButton Toggle(string id){return Control<ToggleButton>(id);}
        bool On(string id){return Toggle(id).IsChecked==true;}
        Field Active {get {return list.SelectedIndex<0?null:layout.Fields[list.SelectedIndex];}}
        static readonly string[] Formats={"PNG","JPG","PDF по файлам","Один PDF"};
        static readonly XmlSerializer Serializer=new XmlSerializer(typeof(Layout));

        [STAThread]
        public static int Main(string[] args)
        {
            bool test=args.Contains("--test");
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
                var app=new Application();
                var ui=new Editor();
                if(test)return ui.Test();
                return app.Run(ui.win);
            }
            catch(Exception ex)
            {
                if(test)File.WriteAllText("failure.log",ex.ToString());
                else MessageBox.Show(ex.GetBaseException().Message,"CertGenLite",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
        public Editor()
        {
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                win=(Window)XamlReader.Load(s);
            win.Width=Math.Min(win.Width,SystemParameters.WorkArea.Width);
            win.Height=Math.Min(win.Height,SystemParameters.WorkArea.Height);
            list=Control<ListBox>("Fields");
            Combo("Font").ItemsSource=Fonts.SystemFontFamilies.Select(f=>f.Source).Distinct().OrderBy(s=>s).ToArray();
            Combo("Format").ItemsSource=Formats;
            Combo("Align").ItemsSource=new[]{"Слева","По центру","Справа"};
            Control<Border>("Sheet").Child=board;
            board.SelectField=i=>{list.SelectedIndex=i;if(i>=0)list.ScrollIntoView(list.SelectedItem);};
            board.Edit=()=>{Box("Pattern").Focus();Box("Pattern").SelectAll();};
            board.Changed=()=>{dirty=true;Hint();};
            list.SelectionChanged+=(s,e)=>{if(!updating)Select();};
            Btn("Add").Click+=(s,e)=>{
                int i=layout.Fields.Count;
                var field=Active==null?new Field():Active.Clone();
                field.Pattern="Новый текст";
                field.Y=Active==null?.43:Math.Min(1-field.H,field.Y+field.H+.012);
                if(Active!=null && Math.Abs(Active.Y-field.Y)<.01)field.Y=.05;
                layout.Fields.Add(field);Rebuild(i);board.Edit();Dirty();
            };
            Btn("Delete").Click+=(s,e)=>{
                int i=list.SelectedIndex;
                if(i>=0){layout.Fields.RemoveAt(i);Rebuild(Math.Min(i,layout.Fields.Count-1));Dirty();}
            };
            Btn("Auto").Click+=(s,e)=>{
                if(layout.Fields.Count>0 && !Yes("Заменить поля и их оформление полями из столбцов?"))return;
                layout.Fields=Generate(table);Rebuild(0);Dirty();
            };
            Btn("Insert").Click+=(s,e)=>{
                var input=Box("Pattern");
                var menu=new ContextMenu{PlacementTarget=Btn("Insert"),Placement=PlacementMode.Bottom,MaxHeight=350};
                foreach(string col in table.Names)
                {
                    var item=new MenuItem{Header=new TextBlock{Text=col}};
                    item.Click+=(o,a)=>{
                        var pos=input.SelectionStart;
                        input.SelectedText="{"+col+"}";input.Select(pos+col.Length+2,0);input.Focus();
                    };
                    menu.Items.Add(item);
                }
                menu.IsOpen=true;
            };
            Box("Pattern").TextChanged+=(s,e)=>UpdateStyle();
            Box("FontSize").TextChanged+=(s,e)=>UpdateStyle();
            Box("FontSize").LostKeyboardFocus+=(s,e)=>{if(Active!=null)ShowSize();};
            Box("FontSize").KeyDown+=(s,e)=>{if(e.Key==Key.Enter)board.Focus();};
            foreach(var name in new[]{"Bold","Italic","Underline","Wrap","Fit"})
                Toggle(name).Click+=(s,e)=>UpdateStyle();
            Combo("Font").SelectionChanged+=(s,e)=>UpdateStyle();
            Combo("Align").SelectionChanged+=(s,e)=>UpdateStyle();
            Control<Slider>("Alpha").ValueChanged+=(s,e)=>UpdateStyle();
            Btn("Color").Click+=(s,e)=>{
                if(Active==null)return;
                using(var d=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(Active.Color)})
                {
                    if(d.ShowDialog()!=Forms.DialogResult.OK)return;
                    Active.Color=string.Format("#{0:X2}{1:X2}{2:X2}",d.Color.R,d.Color.G,d.Color.B);
                    ShowColor();Dirty();
                }
            };
            Btn("New").Click+=(s,e)=>{if(Confirm())Set(new Layout{Demo=false},new Table(),Page.Example(),"");};
            Btn("Demo").Click+=(s,e)=>{if(Confirm())Set(Layout.Example(),Table.Example(),Page.Example(),"");};
            Btn("Save").Click+=(s,e)=>SaveProject();
            Btn("Open").Click+=async(s,e)=>await OpenProject();
            Btn("ChooseImage").Click+=async(s,e)=>await ChooseImage();
            Btn("ChooseData").Click+=async(s,e)=>{
                var d=new OpenFileDialog{Title="Таблица получателей",Filter="Таблицы|*.xlsx;*.xlsm;*.csv;*.tsv;*.txt|Книга Excel|*.xlsx;*.xlsm|Текстовая таблица|*.csv;*.tsv;*.txt"};
                if(d.ShowDialog(win)==true)await ReadData(d.FileName);
            };
            Toggle("Headers").Click+=async(s,e)=>{
                if(layout.DataFile!="")await ReadData(layout.DataFile);
                else {layout.Headers=On("Headers");Dirty();}
            };
            Btn("ChooseFolder").Click+=(s,e)=>{
                using(var d=new Forms.FolderBrowserDialog{Description="Папка для готовых сертификатов",SelectedPath=layout.Folder,ShowNewFolderButton=true})
                {
                    if(d.ShowDialog()!=Forms.DialogResult.OK)return;
                    layout.Folder=d.SelectedPath;Paths();Dirty();
                }
            };
            Btn("Prev").Click+=(s,e)=>Navigate(board.Row-1);
            Btn("Next").Click+=(s,e)=>Navigate(board.Row+1);
            Box("Row").LostKeyboardFocus+=(s,e)=>GoToRow();
            Box("Row").KeyDown+=(s,e)=>{if(e.Key==Key.Enter){GoToRow();board.Focus();}};
            Toggle("Frames").Click+=(s,e)=>{board.Frames=On("Frames");board.InvalidateVisual();Hint();};
            Control<ScrollViewer>("Viewport").SizeChanged+=(s,e)=>Resize();
            Btn("Zoom").Click+=(s,e)=>{zoom=1;Resize();};
            Btn("Plus").Click+=(s,e)=>{zoom=Math.Min(6,zoom*1.25);Resize();};
            Btn("Minus").Click+=(s,e)=>{zoom=Math.Max(.5,zoom/1.25);Resize();};
            Combo("Format").SelectionChanged+=(s,e)=>{if(!updating){layout.Format=Combo("Format").SelectedIndex;Dirty();}};
            Box("Copies").TextChanged+=(s,e)=>{
                if(updating)return;
                int copies;int.TryParse(Box("Copies").Text,out copies);
                layout.Copies=copies;Dirty();
            };
            Btn("Start").Click+=async(s,e)=>await Start();
            win.Closing+=(s,e)=>{
                if(busy){e.Cancel=true;if(cancellation!=null && Yes("Остановить генерацию?"))cancellation.Cancel();}
                else e.Cancel=!Confirm();
            };
            win.PreviewKeyDown+=(s,e)=>{
                if(!busy && Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.S){SaveProject();e.Handled=true;}
            };
            Set(Layout.Example(),Table.Example(),Page.Example(),"");
        }
        void Resize()
        {
            var viewport=Control<ScrollViewer>("Viewport");
            double factor=zoom*Math.Min(Math.Max(100,viewport.ActualWidth-58)/paper.Width,Math.Max(100,viewport.ActualHeight-58)/paper.Height);
            board.Width=paper.Width*factor;board.Height=paper.Height*factor;
            Btn("Zoom").Content=zoom==1?"Вписано":(zoom*100).ToString("0")+" %";
            Label("Dimensions").Text=paper.Width+" × "+paper.Height+" px";
            Btn("Plus").IsEnabled=zoom<6;Btn("Minus").IsEnabled=zoom>.5;
        }
        void Paths()
        {
            Box("ImagePath").Text=layout.Template==""?"Встроенный шаблон А4":layout.Template;
            Box("DataPath").Text=layout.DataFile==""?(layout.Demo?"Пример • 3 записи":"Выберите XLSX или CSV"):layout.DataFile;
            Box("FolderPath").Text=layout.Folder==""?"Выберите папку":layout.Folder;
            foreach(string id in new[]{"ImagePath","DataPath","FolderPath"})Box(id).CaretIndex=Box(id).Text.Length;
        }
        void Set(Layout l,Table t,Page p,string path)
        {
            updating=true;project=path;
            layout=l;table=t;paper=p;
            board.Layout=l;board.Table=t;board.Paper=p;board.Row=0;
            zoom=1;board.Frames=true;Toggle("Frames").IsChecked=true;
            Toggle("Headers").IsChecked=l.Headers;
            Box("Copies").Text=l.Copies.ToString();Combo("Format").SelectedIndex=l.Format;
            Paths();updating=false;Rebuild(0);Resize();dirty=false;
            win.Title="CertGenLite"+(path==""?"":"   •   "+Path.GetFileName(path));
        }
        void Rebuild(int index)
        {
            updating=true;list.Items.Clear();labels.Clear();values.Clear();
            for(int i=0;i<layout.Fields.Count;i++)
            {
                var line=new Grid();
                line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(29)});
                line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(4,GridUnitType.Star)});
                line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(6,GridUnitType.Star)});
                line.Children.Add(new TextBlock{Text=(i+1).ToString("D2"),Foreground=Page.Ink("#617497"),FontSize=12});
                var label=new TextBlock{TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,8,0)};
                var value=new TextBlock{TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Page.Ink("#52647E")};
                Grid.SetColumn(label,1);Grid.SetColumn(value,2);line.Children.Add(label);line.Children.Add(value);
                list.Items.Add(line);labels.Add(label);values.Add(value);
            }
            list.SelectedIndex=layout.Fields.Count==0?-1:index;
            if(list.SelectedIndex>=0)list.ScrollIntoView(list.SelectedItem);
            Label("FieldCount").Text="Поля · "+layout.Fields.Count;
            Btn("Auto").IsEnabled=table.Names.Length>0;
            Btn("Insert").IsEnabled=table.Names.Length>0;
            updating=false;Select();Navigate(board.Row);
        }
        void ShowSize()
        {
            var old=updating;updating=true;
            Box("FontSize").Text=(Active.Size*paper.Height).ToString("0.##");updating=old;
        }
        void ShowColor()
        {
            Control<Border>("Swatch").Background=Page.Ink(Active.Color);Label("Hex").Text=Active.Color;
        }
        void Select()
        {
            updating=true;
            board.Selected=list.SelectedIndex;
            var f=Active;
            Btn("Delete").IsEnabled=f!=null;
            Control<StackPanel>("StylePanel").IsEnabled=f!=null;
            if(f!=null)
            {
                Box("Pattern").Text=f.Pattern;Combo("Font").SelectedItem=f.Font;
                ShowSize();ShowColor();
                Toggle("Bold").IsChecked=f.Bold;Toggle("Italic").IsChecked=f.Italic;
                Toggle("Underline").IsChecked=f.Underline;Toggle("Wrap").IsChecked=f.Wrap;Toggle("Fit").IsChecked=f.Fit;
                Combo("Align").SelectedIndex=f.Align;Control<Slider>("Alpha").Value=f.Opacity*100;
                Label("Percent").Text=Math.Round(f.Opacity*100)+" %";
            }
            else Box("Pattern").Text="";
            updating=false;board.InvalidateVisual();Hint();
        }
        void UpdateStyle()
        {
            if(updating || Active==null)return;
            var f=Active;
            f.Pattern=Box("Pattern").Text;
            if(Combo("Font").SelectedItem!=null)f.Font=(string)Combo("Font").SelectedItem;
            double size;
            if(double.TryParse(Box("FontSize").Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out size) && size>=.1 && size<=3500)
                f.Size=size/paper.Height;
            f.Bold=On("Bold");f.Italic=On("Italic");f.Underline=On("Underline");f.Wrap=On("Wrap");f.Fit=On("Fit");
            f.Opacity=Control<Slider>("Alpha").Value/100;
            Label("Percent").Text=Math.Round(100*f.Opacity)+" %";f.Align=Combo("Align").SelectedIndex;
            RefreshLine(list.SelectedIndex);Dirty();
        }
        void RefreshLine(int i)
        {
            string key=layout.Fields[i].Pattern;
            labels[i].Text=key.Replace("\n"," ").Replace("\r","");labels[i].ToolTip=key;
            string v=table.Fill(key,board.Row);
            values[i].Text=v.Replace("\n"," ").Replace("\r","");values[i].ToolTip=v;
        }
        void Navigate(int i)
        {
            board.Row=Math.Max(0,Math.Min(i,table.Rows.Count-1));
            Box("Row").Text=(board.Row+1).ToString();
            Label("Of").Text="из "+table.Rows.Count;
            Btn("Prev").IsEnabled=board.Row>0;Btn("Next").IsEnabled=board.Row+1<table.Rows.Count;
            for(int k=0;k<layout.Fields.Count;k++)RefreshLine(k);
            board.InvalidateVisual();Hint();
        }
        void GoToRow()
        {
            int row;Navigate(int.TryParse(Box("Row").Text,out row)&&row>0?row-1:board.Row);
        }
        void Dirty(){ dirty=true;board.InvalidateVisual();Hint(); }
        void Hint()
        {
            if(busy)return;
            string missing=table.Missing(layout.Fields);
            Label("Hint").Text=missing!=""?"Нет столбцов: "+missing:layout.Fields.Count==0?"Загрузите таблицу или добавьте текстовое поле.":
                !board.Frames?"Рамки скрыты. Включите их для перемещения полей.":
                "Перетащите поле за текст, измените размер за маркеры. Стрелки сдвигают на 1 px.";
            Btn("Start").Content="Создать "+(layout.Format==3?"общий PDF":"сертификаты")+"   ·   "+((long)table.Rows.Count*layout.Copies)+" экз.";
        }
        static List<Field> Generate(Table t)
        {
            var fields=new List<Field>();
            for(int i=0;i<t.Names.Length;i++)
            {
                double step=Math.Min(.115,.88/t.Names.Length);
                fields.Add(new Field{Pattern="{"+t.Names[i]+"}",Y=.5-step*t.Names.Length/2+i*step,
                    H=step*.92,Size=step*.53});
            }
            return fields;
        }
        bool Yes(string s){return MessageBox.Show(win,s,"CertGenLite",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;}
        bool Confirm()
        {
            if(!dirty)return true;
            var choice=MessageBox.Show(win,"Сохранить изменения проекта?","CertGenLite",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            return choice==MessageBoxResult.No || (choice==MessageBoxResult.Yes && SaveProject());
        }
        void Error(Exception e)
        {
            MessageBox.Show(win,e.GetBaseException().Message,"CertGenLite",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        void Lock(bool state)
        {
            busy=state;
            foreach(string id in new[]{"Left","Right","Header","ExportOptions"})Control<FrameworkElement>(id).IsEnabled=!state;
            Btn("Start").IsEnabled=!state || cancellation!=null;
            if(!state)Hint();
        }
        async Task ChooseImage()
        {
            var d=new OpenFileDialog{Title="Шаблон сертификата",Filter="Изображение или PDF|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif;*.pdf|Все файлы|*.*"};
            if(d.ShowDialog(win)!=true)return;
            Lock(true);
            try
            {
                var p=await Page.Read(d.FileName);
                if(p.Pages>1 && !Yes("В PDF несколько страниц. Использовать первую?"))return;
                layout.Template=d.FileName;
                paper=board.Paper=p;
                Paths();zoom=1;Resize();Select();Dirty();
            }
            catch(Exception e){Error(e);}
            finally{Lock(false);}
        }
        async Task ReadData(string file)
        {
            bool headers=On("Headers");
            Lock(true);
            try
            {
                var t=await Task.Run(()=>Table.Load(file,headers));
                bool untouchedDemo=false;
                if(layout.Demo)
                {
                    var demo=Layout.Example().Fields;
                    untouchedDemo=demo.Count==layout.Fields.Count && demo.Zip(layout.Fields,(a,b)=>
                        typeof(Field).GetFields().All(prop=>Equals(prop.GetValue(a),prop.GetValue(b)))).All(equal=>equal);
                }
                bool reset=layout.Fields.Count==0 || untouchedDemo;
                if(!reset && !table.Names.SequenceEqual(t.Names))
                {
                    var q=MessageBox.Show(win,"Создать поля из столбцов новой таблицы?\n«Нет» сохранит текущее расположение и текст полей.",
                        "Замена таблицы",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                    if(q==MessageBoxResult.Cancel)return;
                    reset=q==MessageBoxResult.Yes;
                }
                if(reset)
                {
                    var generated=Generate(t);
                    if(layout.Template=="" && generated.Count<=4)
                    {
                        var sample=Layout.Example().Fields;
                        for(int i=0;i<generated.Count;i++)
                        {
                            sample[i].Pattern=(i==3 && t.Names[i]=="Номер"?"№ ":"")+generated[i].Pattern;
                            generated[i]=sample[i];
                        }
                    }
                    layout.Fields=generated;
                }
                board.Table=table=t;board.Row=0;
                layout.DataFile=file;layout.Demo=false;layout.Headers=headers;
                Paths();Rebuild(0);Dirty();
            }
            catch(Exception e){Error(e);}
            finally{Toggle("Headers").IsChecked=layout.Headers;Lock(false);}
        }
        bool SaveProject()
        {
            try
            {
                if(layout.Copies<1)throw new InvalidDataException("Укажите количество копий.");
                var d=new SaveFileDialog{Title="Сохранить проект",Filter="Проект CertGenLite|*.cgl",FileName=project==""?"Сертификаты.cgl":Path.GetFileName(project)};
                if(project!="")d.InitialDirectory=Path.GetDirectoryName(project);
                if(d.ShowDialog(win)!=true)return false;
                string tmp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    using(var s=File.Create(tmp))Serializer.Serialize(s,layout);
                    if(File.Exists(d.FileName))File.Replace(tmp,d.FileName,null);
                    else File.Move(tmp,d.FileName);
                }
                finally{if(File.Exists(tmp))File.Delete(tmp);}
                project=d.FileName;win.Title="CertGenLite   •   "+Path.GetFileName(project);dirty=false;return true;
            }
            catch(Exception e){Error(e);return false;}
        }
        static Layout ReadLayout(string file)
        {
            Layout l;
            using(var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000}))
                l=(Layout)Serializer.Deserialize(reader);
            if(l==null || l.Format<0 || l.Format>3 || l.Copies<1 || l.Copies>999 || l.Fields==null || l.Fields.Count>2000)
                throw new InvalidDataException("Повреждён проект.");
            foreach(var f in l.Fields)
            {
                if(f==null || !(f.X>=0 && f.Y>=0 && f.W>0 && f.H>0 && f.X+f.W<=1.00001 && f.Y+f.H<=1.00001 &&
                    f.Opacity>=0 && f.Opacity<=1 && f.Size>0 && f.Size<=3500 && f.Align>=0 && f.Align<=2) ||
                    f.Pattern==null || !System.Text.RegularExpressions.Regex.IsMatch(f.Color??"","^#[0-9A-Fa-f]{6}$"))
                    throw new InvalidDataException("Некорректные параметры поля в проекте.");
            }
            return l;
        }
        string Resolve(string path,string file,string title)
        {
            if(string.IsNullOrEmpty(path))return "";
            if(!path.StartsWith(@"\\") && File.Exists(path))return path;
            string local=Path.Combine(Path.GetDirectoryName(file),Path.GetFileName(path));
            if(File.Exists(local))return local;
            var d=new OpenFileDialog{Title=title+" — "+Path.GetFileName(path)};
            if(d.ShowDialog(win)!=true)throw new OperationCanceledException();
            return d.FileName;
        }
        async Task OpenProject()
        {
            var d=new OpenFileDialog{Filter="Проект CertGenLite|*.cgl"};
            if(d.ShowDialog(win)!=true || !Confirm())return;
            Lock(true);
            try
            {
                var l=ReadLayout(d.FileName);
                l.Template=Resolve(l.Template,d.FileName,"Укажите шаблон");
                l.DataFile=Resolve(l.DataFile,d.FileName,"Укажите таблицу");
                var p=await Page.Read(l.Template);
                var t=l.DataFile==""?(l.Demo?Table.Example():new Table()):await Task.Run(()=>Table.Load(l.DataFile,l.Headers));
                var fonts=(string[])Combo("Font").ItemsSource;
                var absent=l.Fields.Where(f=>!fonts.Contains(f.Font)).ToArray();
                if(absent.Length>0 && !Yes("Некоторые шрифты отсутствуют. Заменить их на Segoe UI?"))return;
                foreach(var f in absent)f.Font="Segoe UI";
                Set(l,t,p,d.FileName);
            }
            catch(OperationCanceledException){}
            catch(Exception e){Error(e);}
            finally{Lock(false);}
        }
        // Render on a separate STA so the UI stays responsive during large batches.
        static Task Worker(Action work)
        {
            var result=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread=new Thread(()=>{
                try{work();result.SetResult(true);}
                catch(OperationCanceledException){result.SetCanceled();}
                catch(Exception e){result.SetException(e);}
                finally{System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();}
            });
            thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();
            return result.Task;
        }
        async Task Start()
        {
            if(cancellation!=null){cancellation.Cancel();Btn("Start").Content="Остановка…";return;}
            try
            {
                Export.Check(layout,table);
                if(layout.Demo && !Yes("Сейчас выбраны демонстрационные данные. Создать пробную партию?"))return;
                if(table.Rows.Count>1 && layout.Fields.All(f=>!table.Names.Any(n=>f.Pattern.Contains("{"+n+"}"))) &&
                   !Yes("В полях нет ссылок на таблицу. Все сертификаты будут одинаковыми. Продолжить?"))return;
            }
            catch(Exception e){Error(e);return;}
            cancellation=new CancellationTokenSource();
            var token=cancellation.Token;
            var bar=Control<ProgressBar>("Progress");
            int total=checked(table.Rows.Count*layout.Copies);
            bar.Value=0;bar.Maximum=total;bar.Visibility=Visibility.Visible;
            Lock(true);
            Btn("Start").Content="Остановить";
            Label("Hint").Text="Создание сертификатов…";
            int done=0;
            IProgress<int> progress=new Progress<int>(n=>{
                if(!busy || token.IsCancellationRequested)return;
                bar.Value=n;Label("Hint").Text="Подготовлено "+n+" из "+total;
            });
            try
            {
                await Worker(()=>Export.Run(layout,table,paper,token,n=>{
                    done=n;if(n%Math.Max(1,total/500)==0 || n==total)progress.Report(n);
                }));
                if(Yes("Готово! "+(layout.Format==3?"Страниц в PDF: ":"Создано файлов: ")+done+"\n"+layout.Folder+"\n\nОткрыть папку?"))
                    System.Diagnostics.Process.Start("explorer.exe","\""+Path.GetFullPath(layout.Folder)+"\"");
            }
            catch(OperationCanceledException)
            {
                MessageBox.Show(win,layout.Format==3?"Генерация остановлена. Общий PDF не сохранён.":"Остановлено. Создано файлов: "+done,"CertGenLite");
            }
            catch(Exception e){Error(e);}
            finally
            {
                bar.Visibility=Visibility.Collapsed;cancellation.Dispose();cancellation=null;Lock(false);
            }
        }
    }
}
