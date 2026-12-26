#if LOCAL_OCR
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class WeDock
{
    [DllImport(U)] static extern uint GetDpiForWindow(IntPtr h);
    long scanAt, lastScan=-5000;
    bool readingList,hadUnread,fromList;
    // Weixin 4 default chat list, measured in device-independent pixels.
    static Bitmap ListStrip(IntPtr h,double scale,int height){
        var image=new Bitmap((int)(264*scale),Math.Min(2000,height));
        using(var g=Graphics.FromImage(image)){
            var dc=g.GetHdc();
            bool ok;
            try{ok=PrintWindow(h,dc,2);}finally{g.ReleaseHdc(dc);}
            if(!ok){image.Dispose();return null;}
        }
        return image;
    }
    static int FindUnread(Bitmap image,double scale){
        if(image==null)return -1;
        int found=0;
        for(double row=103;row*scale+28*scale<image.Height;row+=73){
            int red=0,outer=0;
            for(int y=(int)((row-9)*scale);y<(row+9)*scale;y++)
                for(int x=(int)(111*scale);x<132*scale;x++){
                    Color p=image.GetPixel(x,y);
                    if(p.R>205&&p.G<115&&p.B<135&&p.R-p.G>115){
                        red++;
                        if(x>=122*scale || y<(row-1)*scale)outer++;
                    }
                }
            if(red<25*scale*scale || outer<10*scale*scale)continue;
            if(found!=0)return -1;
            found=(int)(row*scale);
        }
        return found;
    }
    void RememberList(){
        hadUnread=false;
        if(!island||test||IsIconic(target))return;
        try{
            R r;
            if(GetWindowRect(target,out r)){
                double scale=GetDpiForWindow(target)/96.0;
                using(var strip=ListStrip(target,scale,r.b-r.t))hadUnread=FindUnread(strip,scale)!=0;
            }
        }catch(Exception){hadUnread=true;}
    }
    static Bitmap NameBand(Bitmap strip,int row,double scale){
        var box=new Rectangle((int)(131*scale),row,(int)(121*scale),(int)(22*scale));
        using(var crop=strip.Clone(box,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                var large=new Bitmap(box.Width*3,box.Height*3);
                using(var g=Graphics.FromImage(large)){
                    g.Clear(crop.GetPixel(0,0));
                    g.DrawImage(crop,0,0,large.Width,large.Height);
                }
                return large;
            }
    }
    Bitmap ReadBand(){
        var old=new int[11];old[0]=44;
        IntPtr h=target;
        if(!GetWindowPlacement(h,old)||!IsIconic(h)||old[2]!=2)return null;
        int height=old[10]-old[8],width=old[9]-old[7];
        if(height<200||width<480)return null;
        var temp=(int[])old.Clone();
        temp[2]=4; // SW_SHOWNOACTIVATE, no click or navigation.
        temp[7]=SystemInformation.VirtualScreen.Right-1;temp[9]=temp[7]+width;
        double scale=GetDpiForWindow(h)/96.0;
        readingList=true;
        try{
            if(!SetWindowPlacement(h,temp))return null;
            using(var strip=ListStrip(h,scale,height)){
                int row=FindUnread(strip,scale);
                if(row<=0){
                    signalState=row<0?"多个未读或列表不可用":"未检测到会话红点";
                    return null;
                }
                return NameBand(strip,row,scale);
            }
        }finally{
            if(GetForegroundWindow()!=h){if(!SetWindowPlacement(h,old))ShowWindowAsync(h,7);}
            else alignPending=true;
            readingList=false;
        }
    }
    void CheckList(long now){
        if(scanAt==0||now<scanAt)return;
        scanAt=0;
        if(!alert||demo||!island||!folded||senderName!=null||!IsIconic(target)||test)return;
        if(hadUnread){signalState="收起前已有未读，无法确定";return;}
        lastScan=now;
        int id=noticeId;
        try{
            var band=ReadBand();
            if(band==null)return;
            signalState="已找到红点，未识别标题";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate{
                try{
                    using(band){
                        string name=RecognizeTitle(band);
                        if(name==null)return;
                        BeginInvoke((MethodInvoker)delegate{
                            if(id!=noticeId||!folded||!alert||demo||senderName!=null)return;
                            senderName=name;fromList=true;
                            signalState="已识别未读会话";Invalidate();
                        });
                    }
                }catch(Exception){}
            });
        }catch(Exception){signalState="会话列表暂不可用";}
    }
    static bool CheckListOcr(){
        using(var image=new Bitmap(330,750))
        using(var g=Graphics.FromImage(image))
        using(var font=new Font("Microsoft YaHei UI",16,GraphicsUnit.Pixel)){
            g.Clear(Color.White);
            if(FindUnread(image,1.25)!=0)return false;
            g.FillEllipse(Brushes.Red,142,120,17,17);
            g.DrawString("小林同学",font,Brushes.Black,166,130);
            int row=FindUnread(image,1.25);
            if(row<=0)return false;
            using(var band=NameBand(image,row,1.25))
                if(RecognizeTitle(band)!="小林同学")return false;
            g.FillEllipse(Brushes.Red,142,211,17,17);
            return FindUnread(image,1.25)==-1;
        }
    }
}
#else
partial class WeDock
{
    bool fromList, readingList;
    long scanAt, lastScan;
    void CheckList(long now)
    {
    }
    void RememberList()
    {
    }
}
#endif
