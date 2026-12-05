using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Corenook.Bench
{
    /// <summary>Grafikkarten-Last: aufwendiger Raymarching-Shader über OpenGL (ohne Zusatzbibliotheken).</summary>
    public static class GlStress
    {
        const string Frag = @"#version 120
uniform float t; uniform vec2 res;
float map(vec3 p){
  float d = p.y + 1.2;
  for(int i=0;i<7;i++){ float a=float(i)*0.8976+t*0.45; vec3 c=vec3(cos(a)*1.7, sin(a*1.7+t)*0.5, sin(a)*1.7); d=min(d,length(p-c)-0.5); }
  d = min(d, length(p) - 0.8 + 0.08*sin(7.0*p.x+t*2.0)*sin(7.0*p.y+t)*sin(7.0*p.z));
  return d;
}
vec3 nrm(vec3 p){ vec2 e=vec2(0.0015,0.0); return normalize(vec3(map(p+e.xyy)-map(p-e.xyy),map(p+e.yxy)-map(p-e.yxy),map(p+e.yyx)-map(p-e.yyx))); }
void main(){
  vec2 uv=(gl_FragCoord.xy-0.5*res)/res.y;
  vec3 ro=vec3(sin(t*0.25)*5.2,1.3,cos(t*0.25)*5.2);
  vec3 f=normalize(-ro), r=normalize(cross(vec3(0.0,1.0,0.0),f)), u=cross(f,r);
  vec3 rd=normalize(uv.x*r+uv.y*u+1.6*f);
  vec3 bg=mix(vec3(0.03,0.06,0.12), vec3(0.10,0.30,0.55), clamp(uv.y+0.5,0.0,1.0));
  vec3 col=bg; float d=0.0;
  for(int i=0;i<180;i++){ float h=map(ro+rd*d); if(h<0.0008||d>30.0) break; d+=h*0.85; }
  if(d<30.0){
    vec3 p=ro+rd*d; vec3 n=nrm(p); vec3 l=normalize(vec3(0.6,0.9,0.3));
    float dif=max(dot(n,l),0.0); float sh=1.0; float k=0.04;
    for(int j=0;j<64;j++){ float h=map(p+n*0.01+l*k); sh=min(sh,12.0*h/k); k+=clamp(h,0.015,0.25); if(h<0.0004||k>12.0) break; }
    sh=clamp(sh,0.0,1.0);
    float ao=0.0; for(int j=1;j<=8;j++){ float hh=0.05*float(j); ao+=hh-map(p+n*hh); } ao=clamp(1.0-ao*1.6,0.0,1.0);
    vec3 base = p.y<-1.15 ? vec3(0.07,0.11,0.19)+0.05*mod(floor(p.x*2.0)+floor(p.z*2.0),2.0) : vec3(0.18,0.56,0.95);
    col = base*(0.18*ao+dif*sh) + pow(max(dot(reflect(-l,n),-rd),0.0),40.0)*0.7*sh;
    col = mix(col, bg, 1.0-exp(-0.015*d*d));
  }
  gl_FragColor=vec4(pow(col,vec3(0.4545)),1.0);
}";

        [StructLayout(LayoutKind.Sequential)]
        struct PIXELFORMATDESCRIPTOR
        {
            public short nSize, nVersion; public int dwFlags; public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved; public int dwLayerMask, dwVisibleMask, dwDamageMask;
        }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr dc, ref PIXELFORMATDESCRIPTOR p);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr dc, int f, ref PIXELFORMATDESCRIPTOR p);
        [DllImport("gdi32.dll")] static extern bool SwapBuffers(IntPtr dc);
        [DllImport("opengl32.dll")] static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(IntPtr dc, IntPtr rc);
        [DllImport("opengl32.dll")] static extern bool wglDeleteContext(IntPtr rc);
        [DllImport("opengl32.dll")] static extern IntPtr wglGetProcAddress(string name);
        [DllImport("opengl32.dll")] static extern void glViewport(int x, int y, int w, int h);
        [DllImport("opengl32.dll")] static extern void glBegin(int mode);
        [DllImport("opengl32.dll")] static extern void glEnd();
        [DllImport("opengl32.dll")] static extern void glVertex2f(float x, float y);
        [DllImport("opengl32.dll")] static extern void glFinish();
        [DllImport("opengl32.dll")] static extern IntPtr glGetString(int name);

        delegate uint CreateShader(int type);
        delegate void ShaderSource(uint s, int n, string[] src, int[] len);
        delegate void CompileShader(uint s);
        delegate void GetShaderiv(uint s, int p, out int v);
        delegate void GetShaderInfoLog(uint s, int max, out int len, StringBuilder log);
        delegate uint CreateProgram();
        delegate void AttachShader(uint p, uint s);
        delegate void LinkProgram(uint p);
        delegate void UseProgram(uint p);
        delegate int GetUniformLocation(uint p, string name);
        delegate void Uniform1f(int loc, float v);
        delegate void Uniform2f(int loc, float a, float b);
        delegate bool SwapInterval(int i);

        static T Fn<T>(string name) where T : class
        {
            var p = wglGetProcAddress(name);
            if (p == IntPtr.Zero || (long)p <= 3 || (long)p == -1) throw new Exception("OpenGL-Funktion fehlt: " + name);
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        /// <summary>Rendert für die angegebene Zeit und gibt die durchschnittlichen Bilder pro Sekunde zurück.</summary>
        public static double Run(int seconds, Func<bool> stop, Action<double> live)
        {
            using (var form = new Form
            {
                Text = "Corenook Benchmark · Grafikkarte", ClientSize = new Size(1280, 720), StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, BackColor = Color.Black, ShowInTaskbar = true,
            })
            {
                try { form.Icon = UI.Theme.AppIcon; } catch { }
                form.Show();
                Application.DoEvents();
                IntPtr dc = GetDC(form.Handle);
                var pfd = new PIXELFORMATDESCRIPTOR { nSize = (short)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR)), nVersion = 1, dwFlags = 0x4 | 0x20 | 0x1, iPixelType = 0, cColorBits = 32, cDepthBits = 24, iLayerType = 0 };
                int fmt = ChoosePixelFormat(dc, ref pfd);
                if (fmt == 0 || !SetPixelFormat(dc, fmt, ref pfd)) throw new Exception("Pixelformat nicht verfügbar");
                IntPtr rc = wglCreateContext(dc);
                if (rc == IntPtr.Zero || !wglMakeCurrent(dc, rc)) throw new Exception("OpenGL-Kontext nicht verfügbar");
                try
                {
                    try { Fn<SwapInterval>("wglSwapIntervalEXT")(0); } catch { }
                    var createShader = Fn<CreateShader>("glCreateShader");
                    var shaderSource = Fn<ShaderSource>("glShaderSource");
                    var compile = Fn<CompileShader>("glCompileShader");
                    var getiv = Fn<GetShaderiv>("glGetShaderiv");
                    var getLog = Fn<GetShaderInfoLog>("glGetShaderInfoLog");
                    var createProgram = Fn<CreateProgram>("glCreateProgram");
                    var attach = Fn<AttachShader>("glAttachShader");
                    var link = Fn<LinkProgram>("glLinkProgram");
                    var use = Fn<UseProgram>("glUseProgram");
                    var uloc = Fn<GetUniformLocation>("glGetUniformLocation");
                    var u1 = Fn<Uniform1f>("glUniform1f");
                    var u2 = Fn<Uniform2f>("glUniform2f");

                    uint fs = createShader(0x8B30);
                    shaderSource(fs, 1, new[] { Frag }, new[] { Frag.Length });
                    compile(fs);
                    getiv(fs, 0x8B81, out int ok);
                    if (ok == 0) { var sb = new StringBuilder(4096); getLog(fs, 4096, out _, sb); throw new Exception("Shader: " + sb); }
                    uint prog = createProgram(); attach(prog, fs); link(prog); use(prog);
                    int lt = uloc(prog, "t"), lr = uloc(prog, "res");

                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    long frames = 0; double lastT = 0; long lastF = 0;
                    while (sw.Elapsed.TotalSeconds < seconds && !stop() && !form.IsDisposed && form.Visible)
                    {
                        var cs = form.ClientSize;
                        glViewport(0, 0, cs.Width, cs.Height);
                        u1(lt, (float)sw.Elapsed.TotalSeconds);
                        u2(lr, cs.Width, cs.Height);
                        glBegin(7); glVertex2f(-1, -1); glVertex2f(1, -1); glVertex2f(1, 1); glVertex2f(-1, 1); glEnd();
                        SwapBuffers(dc);
                        frames++;
                        double now = sw.Elapsed.TotalSeconds;
                        if (now - lastT >= 1)
                        {
                            double f = (frames - lastF) / (now - lastT);
                            live?.Invoke(f);
                            form.Text = "Corenook Benchmark · Grafikkarte · " + f.ToString("0") + " Bilder/s";
                            lastT = now; lastF = frames;
                        }
                        Application.DoEvents();
                    }
                    glFinish();
                    return frames / Math.Max(0.1, sw.Elapsed.TotalSeconds);
                }
                finally
                {
                    wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                    wglDeleteContext(rc);
                    ReleaseDC(form.Handle, dc);
                }
            }
        }
    }
}
