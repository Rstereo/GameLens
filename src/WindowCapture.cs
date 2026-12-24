
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading;

namespace GameLens {
    // Windows Graphics Capture, using the Windows Runtime installed with Windows.
    // No global screen capture is used by this backend.
    sealed class WindowCapture : IDisposable {
        [DllImport("combase.dll")] static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)]string s,int n,out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IntPtr factory);
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out int level,out IntPtr context);
        [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr device);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out RECT r,int size);
        [StructLayout(LayoutKind.Sequential)] struct RECT {public int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)] struct Desc {public uint W,H,Mips,Array,Format,Count,Quality,Usage,Bind,Cpu,Misc;}
        [StructLayout(LayoutKind.Sequential)] struct Mapped {public IntPtr Data;public uint Pitch,Depth;}
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int MakeItem(IntPtr self,IntPtr hwnd,ref Guid iid,out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetInterface(IntPtr self,ref Guid iid,out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GetDesc(IntPtr self,out Desc desc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTexture(IntPtr self,ref Desc desc,IntPtr init,out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CopyResource(IntPtr self,IntPtr dest,IntPtr src);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Map(IntPtr self,IntPtr resource,uint sub,uint kind,uint flags,out Mapped data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Unmap(IntPtr self,IntPtr resource,uint sub);
        static T Method<T>(IntPtr p,int slot) where T:class {
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size),typeof(T)) as T;
        }
        static void HR(int h){Marshal.ThrowExceptionForHR(h);}
        static IntPtr QI(IntPtr p,string id){IntPtr q;Guid g=new Guid(id);HR(Marshal.QueryInterface(p,ref g,out q));return q;}
        static Type RT(string s){return Type.GetType(s+", Windows, ContentType=WindowsRuntime",true);}
        static object Obj(IntPtr p){try{return Marshal.GetObjectForIUnknown(p);}finally{Marshal.Release(p);}}
        static void Close(object o){if(o==null)return;try{var d=o as IDisposable;if(d!=null)d.Dispose();}catch{}}
        readonly IntPtr hwnd;
        IntPtr device,context,staging;
        uint sw,sh,format;
        object item,pool,session,winDevice;
        Type poolType,frameType;
        object poolSize;
        bool disposed;
        public WindowCapture(IntPtr window) {
            hwnd=window;
            string stage="D3D11";
            try {
                int level;
                int hr=D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out device,out level,out context);
                if(hr<0)HR(D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out device,out level,out context));
                stage="DXGI device";IntPtr dx=QI(device,"54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                try{IntPtr w;HR(CreateDirect3D11DeviceFromDXGIDevice(dx,out w));winDevice=Obj(w);}finally{Marshal.Release(dx);}
                stage="capture item";string name="Windows.Graphics.Capture.GraphicsCaptureItem"; IntPtr h,f;
                HR(WindowsCreateString(name,name.Length,out h));
                try {
                    Guid interop=new Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
                    HR(RoGetActivationFactory(h,ref interop,out f));
                    try{
                        Guid iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
                        IntPtr p;HR(Method<MakeItem>(f,3)(f,hwnd,ref iid,out p));item=Obj(p);
                    }finally{Marshal.Release(f);}
                }finally{WindowsDeleteString(h);}
                stage="WinRT projection";Type itemType=RT(name);
                poolSize=itemType.GetProperty("Size").GetValue(item,null);
                poolType=RT("Windows.Graphics.Capture.Direct3D11CaptureFramePool");
                frameType=RT("Windows.Graphics.Capture.Direct3D11CaptureFrame");
                var pixel=Enum.ToObject(RT("Windows.Graphics.DirectX.DirectXPixelFormat"),87);
                stage="frame pool";pool=poolType.GetMethod("CreateFreeThreaded").Invoke(null,new[]{winDevice,pixel,(object)2,poolSize});
                stage="capture session";session=poolType.GetMethod("CreateCaptureSession").Invoke(pool,new[]{item});
                var st=RT("Windows.Graphics.Capture.GraphicsCaptureSession");
                var cursor=st.GetProperty("IsCursorCaptureEnabled");if(cursor!=null)cursor.SetValue(session,false,null);
                st.GetMethod("StartCapture").Invoke(session,null);
            }catch(Exception ex){Dispose();throw new InvalidOperationException(stage+": "+ex.GetBaseException().Message,ex);}
        }
        Bitmap ReadTexture(object surface,int width,int height){
            IntPtr unk=Marshal.GetIUnknownForObject(surface),access=IntPtr.Zero,tex=IntPtr.Zero;
            try{
                access=QI(unk,"a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");
                Guid iid=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                HR(Method<GetInterface>(access,3)(access,ref iid,out tex));
                Desc d;Method<GetDesc>(tex,10)(tex,out d);
                if(d.W==0 || d.H==0 || d.W>8192 || d.H>8192 || d.Format!=87)return null;
                if(staging==IntPtr.Zero || sw!=d.W || sh!=d.H || format!=d.Format){
                    if(staging!=IntPtr.Zero){Marshal.Release(staging);staging=IntPtr.Zero;}
                    sw=d.W;sh=d.H;format=d.Format;d.Usage=3;d.Bind=0;d.Cpu=0x20000;d.Misc=0;
                    HR(Method<CreateTexture>(device,5)(device,ref d,IntPtr.Zero,out staging));
                }
                Method<CopyResource>(context,47)(context,staging,tex);
                Mapped map;HR(Method<Map>(context,14)(context,staging,0,1,0,out map));
                try{
                    width=Math.Min(width,(int)sw);height=Math.Min(height,(int)sh);
                    if(width<=0||height<=0)return null;
                    var image=new Bitmap(width,height,PixelFormat.Format32bppRgb);
                    var bits=image.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
                    try{byte[] row=new byte[width*4];for(int y=0;y<height;y++){
                        Marshal.Copy(IntPtr.Add(map.Data,y*(int)map.Pitch),row,0,row.Length);
                        Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
                    }}finally{image.UnlockBits(bits);}
                    return image;
                }finally{Method<Unmap>(context,15)(context,staging,0);}
            }finally{if(tex!=IntPtr.Zero)Marshal.Release(tex);if(access!=IntPtr.Zero)Marshal.Release(access);Marshal.Release(unk);}
        }
        public Bitmap Read(){
            if(disposed)return null;
            object frame=null;
            try{
                for(int i=0;i<4;i++){
                    object next=poolType.GetMethod("TryGetNextFrame").Invoke(pool,null);
                    if(next==null)break;Close(frame);frame=next;
                }
                if(frame==null)return null;
                object size=frameType.GetProperty("ContentSize").GetValue(frame,null);
                int w=(int)size.GetType().GetField("Width").GetValue(size),h=(int)size.GetType().GetField("Height").GetValue(size);
                if(!size.Equals(poolSize)){
                    Close(frame);frame=null;poolSize=size;
                    poolType.GetMethod("Recreate").Invoke(pool,new[]{winDevice,Enum.ToObject(RT("Windows.Graphics.DirectX.DirectXPixelFormat"),87),(object)2,size});
                    return null;
                }
                using(var all=ReadTexture(frameType.GetProperty("Surface").GetValue(frame,null),w,h)){
                    if(all==null)return null;
                    RECT r;if(DwmGetWindowAttribute(hwnd,9,out r,16)!=0)return null;
                    var c=Win.Client(hwnd);
                    var crop=new Rectangle(c.X-r.L,c.Y-r.T,c.Width,c.Height);
                    if(!new Rectangle(Point.Empty,all.Size).Contains(crop))return null;
                    return all.Clone(crop,PixelFormat.Format32bppRgb);
                }
            }finally{Close(frame);}
        }
        public void Dispose(){
            if(disposed)return;disposed=true;Close(session);Close(pool);Close(winDevice);
            if(staging!=IntPtr.Zero)Marshal.Release(staging);
            if(context!=IntPtr.Zero)Marshal.Release(context);
            if(device!=IntPtr.Zero)Marshal.Release(device);
        }
    }
}
