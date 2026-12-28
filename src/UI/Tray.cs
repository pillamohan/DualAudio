using System;
using System.Windows;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace DualAudio
{
    internal partial class MainView
    {
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem statusItem, pauseItem, resumeItem;
        readonly Forms.ToolStripMenuItem[] outputs=new Forms.ToolStripMenuItem[Audio.Plan.MaxOutputs];
        void TraySetup()
        {
            var menu=new Forms.ContextMenuStrip();
            statusItem=new Forms.ToolStripMenuItem("DualAudio"){Enabled=false};
            menu.Items.Add(statusItem);
            for(int i=0;i<outputs.Length;i++)
            {
                outputs[i]=new Forms.ToolStripMenuItem {Enabled=false};
                menu.Items.Add(outputs[i]);
            }
            pauseItem=new Forms.ToolStripMenuItem("Pause",null,delegate{paused=true;Submit();Status();});
            resumeItem=new Forms.ToolStripMenuItem("Resume",null,delegate{paused=false;Submit();Status();});
            menu.Items.AddRange(new Forms.ToolStripItem[]{
                new Forms.ToolStripSeparator(),pauseItem,resumeItem,
                new Forms.ToolStripSeparator(),new Forms.ToolStripMenuItem("Open DualAudio",null,delegate{Restore();}),
                new Forms.ToolStripMenuItem("Exit",null,delegate{Window.Close();})});
            tray=new Forms.NotifyIcon{Text="DualAudio",ContextMenuStrip=menu,
                Icon=Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),Visible=true};
            tray.DoubleClick+=delegate{Restore();};
            Window.StateChanged+=delegate{if(Window.WindowState==WindowState.Minimized && options.Tray) Window.Hide();};
        }
        internal void Restore()
        {
            Window.Show();
            Window.WindowState=WindowState.Normal;
            Window.Activate();
        }
        void TrayStatus(string status)
        {
            if(tray==null) return;
            string title="DualAudio · "+status;
            if(tray.Text!=title) tray.Text=title;
            statusItem.Text=title;
            for(int i=0;i<outputs.Length;i++)
            {
                outputs[i].Available=i<VisibleCount;
                outputs[i].Text="Output "+(i+1)+": "+(String.IsNullOrEmpty(options.Id[i])?"Select a device":
                    (options.Name[i]??"").Replace("&","&&")+(available[i]?"":" (offline)"));
            }
            pauseItem.Enabled=running && !paused && !router.Testing;
            resumeItem.Enabled=running && paused && !router.Testing;
        }
    }
}