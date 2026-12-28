using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bloch
{
    // Named entries and the last edited draft are ordinary, portable, one-layer
    // projects. No application data or machine-specific paths live in them.
    sealed class PulseLibrary
    {
        readonly string directory;
        public PulseLibrary(string home)
        {
            directory=Path.Combine(Path.GetFullPath(home),"BlochStudio-data");
        }

        string Entry(string name)
        {
            if (name!=null && (string.IsNullOrWhiteSpace(name) || name.Length>64 ||
                name.IndexOfAny(Path.GetInvalidFileNameChars())>=0))
                throw new InvalidDataException("Choose a waveform name with 1–64 valid filename characters.");
            string file=Path.Combine(directory,name==null ? "Draft.bloch" : "Pulse - "+name+".bloch");
            if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)),directory,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid waveform name.");
            if (Directory.Exists(directory) && (File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)
                CheckLink(directory);
            if (File.Exists(file) && (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
                CheckLink(file);
            return file;
        }

        // OneDrive cloud placeholders can be reparse points too. Reject name
        // surrogates (junctions and symlinks) without rejecting cloud files.
        static void CheckLink(string path)
        {
            using (var handle=OpenReparse(path,0,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero))
            {
                uint returned;
                var buffer=new byte[16384];
                if (handle.IsInvalid || !ReadTag(handle,0x900a8,IntPtr.Zero,0,buffer,(uint)buffer.Length,out returned,IntPtr.Zero)
                    || returned<4 || (BitConverter.ToUInt32(buffer,0)&0x20000000)!=0)
                    throw new IOException("The library cannot use a redirected path.");
            }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle OpenReparse(string path,uint access,uint share,
            IntPtr security,uint creation,uint flags,IntPtr template);
        [System.Runtime.InteropServices.DllImport("kernel32.dll",EntryPoint="DeviceIoControl")]
        static extern bool ReadTag(Microsoft.Win32.SafeHandles.SafeFileHandle h,uint command,IntPtr input,uint inputLength,
            byte[] buffer,uint length,out uint written,IntPtr overlapped);


        public string[] Names()
        {
            Entry(null);
            if (!Directory.Exists(directory)) return new string[0];
            return Directory.GetFiles(directory,"Pulse - *.bloch").Select(p=>Path.GetFileNameWithoutExtension(p).Substring(8))
                .OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        public static Figure Snapshot(Figure f)
        {
            var layer=f.Active.Copy();
            layer.Offset=0;
            layer.Name="Control sequence";
            layer.Visible=true;
            return new Figure { Layers={layer}, Frame=f.Frame, Time=f.Active.Local(f.Time), RunSeconds=f.RunSeconds,
                Loop=f.Loop, Theme=f.Theme };
        }

        public void Put(string name, Figure f, bool overwrite)
        {
            string file=Entry(name);
            var snapshot=Snapshot(f);
            Directory.CreateDirectory(directory);
            if (!overwrite && File.Exists(file)) throw new IOException("That name exists. Use Update or choose a new name.");
            Project.WriteFile(file,s=>Project.Save(snapshot,s));
        }

        public Figure Get(string name)
        {
            string file=Entry(name);
            if (name==null && !File.Exists(file)) return null;
            using (var stream=File.OpenRead(file))
            {
                var result=Project.Load(stream);
                if (result.Layers.Count!=1 || result.Active.Run==null) throw new InvalidDataException("Expected one simulated pulse.");
                return Snapshot(result);
            }
        }
    }

    sealed partial class Editor
    {
        PulseLibrary library;
        DispatcherTimer recovery;
        Figure pendingDraft;
        bool recoveryBlocked;

        void PrepareLibrary(string path)
        {
            library=new PulseLibrary(path);
            recovery=new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromMilliseconds(700) };
            recovery.Tick+=delegate { FlushRecovery(); };
            if (window!=null) window.Closed+=delegate { FlushRecovery(); };
        }

        Figure RecoverDraft()
        {
            if (library==null) return null;
            try
            {
                var f=library.Get(null);
                if (f!=null) unit=TimeUnit(f.Duration);
                return f;
            }
            catch (Exception ex)
            {
                recoveryBlocked=true;
                Text("RecoveryStatus").Text="Draft unavailable. Automatic saving is off to protect the file. "+ex.Message;
                return null;
            }
        }

        void QueueRecovery()
        {
            if (library==null || recoveryBlocked || Scene.Active.Run==null || Scene.Active.Run.Preview) return;
            pendingDraft=Scene;
            recovery.Stop();
            recovery.Start();
        }

        void FlushRecovery()
        {
            if (recovery==null) return;
            recovery.Stop();
            if (pendingDraft==null) return;
            try { library.Put(null,pendingDraft,true); Text("RecoveryStatus").Text=""; }
            catch (Exception) { Text("RecoveryStatus").Text="Draft recovery unavailable. Use Save to keep this pulse."; }
            pendingDraft=null;
        }

        void Library()
        {
            if (library==null) return;
            string[] names=library.Names();
            var form=new Form(window,Root,"Waveform library","Apply",466);
            form.Note("Save one simulated layer, its reference and frame settings in BlochStudio-data beside the app. Loading replaces the selected simulation and can be undone.");
            int action=0, selected=0;
            var actions=new[] {"Save new","Load","Update","Duplicate saved pulse"};
            form.Choice("Action",names.Length==0 ? actions.Take(1).ToArray() : actions,0,i=>action=i);
            if (names.Length>0) form.Choice("Saved pulse",names,0,i=>selected=i);
            var name=form.Row("New name",new TextBox { MaxLength=64 });
            Figure entry=null;
            if (!form.Accept(()=>{
                if (action==1) entry=library.Get(names[selected]);
                else if (action==2) library.Put(names[selected],Scene,true);
                else library.Put(name.Text.Trim(),action==0 ? Scene : library.Get(names[selected]),false);
            })) return;
            if (entry==null) return;
            unit=TimeUnit(entry.Duration);
            Edit(f=>{
                var previous=f.Active;
                var next=entry.Active.Copy();
                next.Color=previous.Color;
                next.Name=previous.Name;
                next.Offset=previous.Offset;
                f.Layers[f.Selected]=next;
                f.Frame=entry.Frame;
                f.Seek(entry.Time+next.Offset);
            });
        }
    }
}
