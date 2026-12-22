using System;
using NAudio;
using NAudio.Wave;
namespace Mueen {
/// مايك الجهاز، ما اختاره صاحبه في إعدادات ويندوز
class Mic : IMic {
  WaveInEvent w; readonly object gate = new object();
  public void Start(Action<float[]> feed) {
    Stop(); if (WaveInEvent.DeviceCount == 0) throw new MicError("لا يوجد مايك موصول بهذا الجهاز.");
    var n = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 80 }; n.DataAvailable += (o, e) => { var x = new float[e.BytesRecorded / 2]; for (int i = 0; i < x.Length; i++) x[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f; if (x.Length > 0) feed(x); };
    try { n.StartRecording(); } catch (MmException) { n.Dispose(); throw new MicError("لم يفتح المايك. تأكد أن ويندوز يسمح للبرامج باستعماله، وأن برنامجًا آخر لا يستعمله."); } lock (gate) w = n;
  }
  public void Stop() { WaveInEvent n; lock (gate) { n = w; w = null; } if (n == null) return; n.RecordingStopped += (o, e) => n.Dispose(); try { n.StopRecording(); } catch (MmException) { } }
}
}
