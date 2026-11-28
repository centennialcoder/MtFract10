using System;
using System.IO;
using System.Reflection;
using System.Text;

public class cErrlog
{
	//The same error (type and stack trace) is written in full once, then only as a one-line count at
	//10, 100, 1000, ... repeats, so an error hit for every pixel cannot fill the disk (it once grew to 411 MB).
	private static readonly System.Collections.Generic.Dictionary<string, long> _seen =
		new System.Collections.Generic.Dictionary<string, long>();

	/// <summary>True if this error should be written in full; otherwise writes the repeat count when it reaches a power of 10.</summary>
	private static bool FirstTime(Exception Ex, string sFilename)
	{
		string key = Ex.GetType().FullName + "|" + Ex.StackTrace;
		long count;
		lock (_seen)
		{
			_seen.TryGetValue(key, out count);
			_seen[key] = ++count;
		}
		if (count == 1) return true;
		long p = 10;
		while (p < count && p < long.MaxValue / 10) p *= 10;
		if (p == count)
		{
			try
			{
				File.AppendAllText(sFilename, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " The error above (" +
					Ex.GetType().Name + ": " + Ex.Message + ") has now happened " + count.ToString("#,0") + " times\r\n\r\n");
			}
			catch (Exception) { }
		}
		return false;
	}

	//Global Error handler class to be called from every catch block
	//	Doesn't use WinForms classes	so can be called by DLL's
	public static void Log(Exception Ex)
	{
		string sPath;
		string sFilename;
		DateTime dt = DateTime.Now;
		StringBuilder sMsg = new StringBuilder("");
		StreamWriter MyWriter;
		try
		{
			Assembly assem = Assembly.GetExecutingAssembly();
			AssemblyName an = assem.GetName();
			Module Mod = assem.ManifestModule;
			sPath = assem.Location;
			//remove .exe, add Errors.txt
			sFilename = sPath.Substring(0, sPath.Length - 4) + " Errors.txt";
			if (!FirstTime(Ex, sFilename)) return;
			//Open error log to append
			MyWriter = new StreamWriter(sFilename,true);

			//Create Error message
			sMsg.Append(dt.ToString("yyyy-MM-dd HH:mm:ss.fff"));
			sMsg.Append(" " + Mod.Name + " Version " + an.Version.ToString() + "\r\n");
			sMsg.Append(Ex.ToString());
			if (Ex.InnerException != null)
				sMsg.Append(Ex.InnerException.ToString());
			sMsg.Append("\r\n------------------------------------------\r\n");

			//Write to Log
			MyWriter.WriteLine(sMsg);
			MyWriter.Close();

		}
		catch(Exception e)
		{
		//Can't write to log - this statement prevents compiler warning
			Console.WriteLine(e.Message);
		}
	}

	public static void Log(Exception Ex, string sComment)
	{
		string sPath;
		string sFilename;
		DateTime dt = DateTime.Now;
		StringBuilder sMsg = new StringBuilder("");
		StreamWriter MyWriter;
		try
		{
			Assembly assem = Assembly.GetExecutingAssembly();
			AssemblyName an = assem.GetName();
			Module Mod = assem.ManifestModule;
			sPath = assem.Location;
			//remove .exe, add Errors.txt
			sFilename = sPath.Substring(0, sPath.Length - 4) + " Errors.txt";
			if (!FirstTime(Ex, sFilename)) return;
			//Open error log to append
			MyWriter = new StreamWriter(sFilename, true);

			//Create Error message
			sMsg.Append(dt.ToString("yyyy-MM-dd HH:mm:ss.fff"));
			sMsg.Append(" " + Mod.Name + " Version " + an.Version.ToString() + "\r\n");
			sMsg.Append(sComment + "\r\n");
			sMsg.Append(Ex.ToString());
			if (Ex.InnerException != null)
				sMsg.Append(Ex.InnerException.ToString());
			sMsg.Append("\r\n------------------------------------------\r\n");

			//Write to Log
			MyWriter.WriteLine(sMsg);
			MyWriter.Close();

		}
		catch (Exception e)
		{
			//Can't write to log - this statement prevents compiler warning
			Console.WriteLine(e.Message);
		}
	}

	//Catches thread exceptions
	public static void UIThreadException(object sender, System.Threading.ThreadExceptionEventArgs t)
	{
		Log(t.Exception);	
	}

	//logs unhandled exceptions
	public static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
	{
		Exception ex = (Exception)e.ExceptionObject;
		Log(ex);
		//program will now terminate
	}
}
