using System;
namespace log4net {
  public interface ILog { void Info(object m); void Warn(object m, Exception e); void Error(object m, Exception e); }
  public class LogImpl : ILog {
    public static System.Collections.Generic.List<string> Lines = new System.Collections.Generic.List<string>();
    public virtual void Info(object m) { Lines.Add("INFO " + m); } public virtual void Info(object m, Exception e) { Lines.Add("INFO " + m); }
    public virtual void Warn(object m) { Lines.Add("WARN " + m); } public virtual void Warn(object m, Exception e) { Lines.Add("WARN " + m + (e != null ? " | " + e.GetType().Name : "")); }
    public virtual void Error(object m) { Lines.Add("ERROR " + m); } public virtual void Error(object m, Exception e) { Lines.Add("ERROR " + m); }
  }
  public static class LogManager {
    public static ILog GetLogger(string name) { return new LogImpl(); }
    public static ILog GetLogger(Type t) { return new LogImpl(); }
    public static ILog GetLogger(string repo, string name) { return new LogImpl(); }
  }
}
