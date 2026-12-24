using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CertGenLite
{
    partial class Editor
    {
        static void Require(bool ok,string msg){if(!ok)throw new Exception(msg);}
        static void Log(string text){File.AppendAllText("test.log",text+Environment.NewLine);}
        int Test()
        {
            win.Width=1340;win.Height=870;win.ShowInTaskbar=false;
            win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=-5000;win.Top=-5000;
            win.ContentRendered+=async(s,e)=>{
                try
                {
                    win.UpdateLayout();
                    Log("Loaded "+board.ActualWidth+" x "+board.ActualHeight);
                    var root=(FrameworkElement)win.Content;
                    var snap=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
                    snap.Render(root);
                    using(var file=File.Create("UI.png"))Export.Image(file,snap,96,false);
                    using(var file=File.Create("Template.png"))Export.Image(file,paper.Background,paper.Dpi,false);
                    Require(board.ActualWidth>300 && board.Selected==0 && table.Rows.Count==3,"initial UI");
                    var t=Table.Load("Example.xlsx",true);
                    Require(t.Rows.Count==3 && t.Rows[0][2]=="24.12.2026" && t.Rows[2][3]=="CG-003","xlsx "+string.Join(";",t.Rows[0]));
                    Require(t.Rows[0].SequenceEqual(table.Rows[0]),"demo records");
                    var csv=Table.Load("Example.csv",true);
                    Require(csv.Rows[0].SequenceEqual(t.Rows[0]) && Table.Load("Example.csv",false).Rows.Count==4,"CSV");
                    File.WriteAllText("check.csv","Имя;Город\r\n\"Макс; А\";\"Но\"\"вый\nгород\"",System.Text.Encoding.GetEncoding(1251));
                    var c=Table.Load("check.csv",true);
                    Require(c.Fill("{Имя}: {Город}",0)=="Макс; А: Но\"вый\nгород","quoting");
                    Log("Excel and CSV OK");
                    table=board.Table=t;
                    Navigate(2);Require(values[0].Text.Contains("Миронова"),"navigation");
                    Box("Pattern").Text="{ФИО} / {Номер}";Require(values[0].Text.EndsWith("CG-003"),"update");
                    Box("Pattern").Text="{ФИО}";
                    Btn("Add").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    Require(layout.Fields.Count==5,"Add");
                    Btn("Delete").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    Require(layout.Fields.Count==4,"Delete");
                    using(var f=File.Create("check.cgl"))Serializer.Serialize(f,layout);
                    Require(ReadLayout("check.cgl").Fields.Count==4,"project");
                    Log("Editing OK");
                    var p=await Page.Read("Template.png");Require(p.Width==2970,"PNG read");
                    layout.Copies=2;
                    var stamp=Guid.NewGuid().ToString("N").Substring(0,6);
                    for(int i=0;i<4;i++)
                    {
                        layout.Folder=Path.GetFullPath("run"+stamp+"-"+i);
                        layout.Format=i;
                        await Worker(()=>Export.Run(layout,table,p, CancellationToken.None,n=>{}));
                        var files=Directory.GetFiles(layout.Folder);
                        Require(files.Length==(i==3?1:6),"count");
                        Log(Formats[i]+" OK "+files[0]);
                        if(i==3)
                        {
                            File.Copy(files[0],"Check.pdf",true);
                            var pdf=await Page.Read(files[0]);
                            Require(pdf.Pages==6 && Math.Abs(pdf.Width-3508)<4,"PDF pages "+pdf.Pages+" width "+pdf.Width);
                            Log("PDF loaded "+pdf.Width+" x "+pdf.Height);
                        }
                        if(i==1)Require((await Page.Read(files[0])).Width==2970,"jpg");
                    }
                    layout.Format=0;
                    layout.Copies=1;
                    layout.Folder=Path.GetFullPath("run"+stamp+"-0");
                    var self=new Table{Names=t.Names,Rows=t.Rows.Take(1).ToList()};
                    var small=new Page(420,297){Background=p.Background};
                    await Worker(()=>Export.Run(layout,self,small,CancellationToken.None,n=>{}));
                    await Worker(()=>Export.Run(layout,self,small,CancellationToken.None,n=>{}));
                    Require(Directory.GetFiles(layout.Folder).Length==8,"name collision");
                    try
                    {
                        await Worker(()=>Export.Run(layout,self,small,new CancellationToken(true),n=>{}));
                        throw new Exception("cancel missed");
                    }
                    catch(OperationCanceledException){}
                    Require(Directory.GetFiles(layout.Folder).Length==8,"cancel");
                    Log("Collision and cancellation OK");
                    Log("PASS");Application.Current.Shutdown(0);
                }
                catch(Exception ex){File.WriteAllText("failure.log",ex.ToString());Application.Current.Shutdown(1);}
            };
            return Application.Current.Run(win);
        }
    }
}
