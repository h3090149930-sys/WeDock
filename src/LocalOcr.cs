#if LOCAL_OCR
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

partial class WeDock
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    static string RecognizeTitle(Bitmap image)
    {
        var engine=OcrEngine.TryCreateFromUserProfileLanguages();
        if(engine==null)return null;
        int w=image.Width,h=image.Height;
        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        byte[] bytes=new byte[w*h*4];
        try{Marshal.Copy(data.Scan0,bytes,0,bytes.Length);}
        finally{image.UnlockBits(data);}
        using(var frame=new SoftwareBitmap(BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
            frame.CopyFromBuffer(bytes.AsBuffer());
            var result=engine.RecognizeAsync(frame).AsTask().GetAwaiter().GetResult();
            foreach(var line in result.Lines){
                string text=System.Text.RegularExpressions.Regex.Replace(line.Text.Trim(),@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])","");
                return SafeName(text.Trim('|',' ','丨'));
            }
        }
        return null;
    }
    static string PopupOcr(IntPtr h,int pid){
        int actual;GetWindowThreadProcessId(h,out actual);
        R r;
        if(pid!=actual||!IsWindowVisible(h)||!GetWindowRect(h,out r))return null;
        int w=r.r-r.l,ht=r.b-r.t;
        if(w<180||w>660||ht<54||ht>350)return null;
        using(var top=new Bitmap(w,Math.Min(ht/2,86))){
            using(var g=Graphics.FromImage(top)){
                var dc=g.GetHdc();
                try{if(!PrintWindow(h,dc,2))return null;}
                finally{g.ReleaseHdc(dc);}
            }
            var rect=new Rectangle(w/5,4,w*7/10,top.Height-4);
            using(var title=top.Clone(rect,PixelFormat.Format32bppArgb))
            using(var large=new Bitmap(title,title.Width*2,title.Height*2))
                return RecognizeTitle(large);
        }
    }
    static bool CheckOcr(){
        using(var bmp=new Bitmap(420,88))
        using(var g=Graphics.FromImage(bmp))
        using(var font=new Font("Microsoft YaHei UI",32)){
            g.Clear(Color.White);g.DrawString("小林同学",font,Brushes.Black,12,6);
            if(RecognizeTitle(bmp)!="小林同学")return false;
            using(var f=new System.Windows.Forms.Form()){
                f.FormBorderStyle=System.Windows.Forms.FormBorderStyle.None;
                f.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
                f.Bounds=new Rectangle(100,100,360,120);
                f.BackColor=Color.White;
                f.Paint+=(s,e)=>{using(var small=new Font("Microsoft YaHei UI",16))e.Graphics.DrawString("小林同学",small,Brushes.Black,85,12);};
                f.Show();f.Refresh();
                return PopupOcr(f.Handle,System.Diagnostics.Process.GetCurrentProcess().Id)=="小林同学";
            }
        }
    }
}
#endif
