using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UACPass.Interop;

namespace UACPass.Core
{
    /// <summary>从 shell 图标列表取高清图标，带缓存。</summary>
    public static class IconCache
    {
        private static readonly Dictionary<string, ImageSource> Cache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Sync = new object();
        private static readonly Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");

        public static ImageSource Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (Sync)
            {
                ImageSource cached;
                if (Cache.TryGetValue(path, out cached)) return cached;
            }

            ImageSource img = null;
            try { img = LoadFromShell(path); } catch { }

            lock (Sync) { Cache[path] = img; }
            return img;
        }

        public static ImageSource GetForEntry(AppEntry e)
        {
            if (e == null || string.IsNullOrEmpty(e.Target)) return null;
            return Get(e.Target);
        }

        private static ImageSource LoadFromShell(string path)
        {
            string probe = path;
            bool useFallbackAttrs = false;
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                probe = Path.GetFileName(path);
                if (string.IsNullOrEmpty(probe)) probe = ".exe";
                useFallbackAttrs = true;
            }

            var info = new Shell.SHFILEINFO();
            uint flags = Shell.SHGFI_SYSICONINDEX;
            uint attrs = 0;
            if (useFallbackAttrs)
            {
                attrs = Shell.FILE_ATTRIBUTE_NORMAL;
                flags |= Shell.SHGFI_USEFILEATTRIBUTES;
            }

            IntPtr res = Shell.SHGetFileInfo(probe, attrs, ref info, (uint)Marshal.SizeOf(info), flags);
            int index = info.iIcon;

            Guid iid = IID_IImageList;
            Shell.IImageList list;
            int hr = Shell.SHGetImageList(Shell.SHIL_EXTRALARGE, ref iid, out list);
            if (hr != 0 || list == null)
            {
                Guid iid2 = IID_IImageList;
                hr = Shell.SHGetImageList(Shell.SHIL_LARGE, ref iid2, out list);
            }

            if (list != null)
            {
                IntPtr hIcon;
                if (list.GetIcon(index, Shell.ILD_TRANSPARENT, out hIcon) == 0 && hIcon != IntPtr.Zero)
                {
                    try
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(48, 48));
                        src.Freeze();
                        return src;
                    }
                    finally { Shell.DestroyIcon(hIcon); }
                }
                Marshal.ReleaseComObject(list);
            }

            // 退路：SHGetFileInfo 直接拿 HICON
            flags = Shell.SHGFI_ICON | Shell.SHGFI_LARGEICON;
            res = Shell.SHGetFileInfo(probe, attrs, ref info, (uint)Marshal.SizeOf(info), flags);
            if (info.hIcon != IntPtr.Zero)
            {
                try
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    src.Freeze();
                    return src;
                }
                finally { Shell.DestroyIcon(info.hIcon); }
            }

            return null;
        }

        public static void Clear()
        {
            lock (Sync) Cache.Clear();
        }
    }
}
