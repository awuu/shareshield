using StageLab;

var options = new Options(args);
int limit = options.Get("limit", 90);
using var hardStop = new Timer(_ => { Console.Error.WriteLine("Stopped after the time limit. " + LeakTest.Progress); System.Diagnostics.Process.GetCurrentProcess().Kill(); }, null, limit * 1000, Timeout.Infinite);
try
{
    return options.Command switch
    {
        "measure" => Measure.Run(options),
        "browser" => await BrowserTest.Run(options),
        "leak" => LeakTest.Run(options),
        "shot" => Shot(options),
        "icon" => IconMaker.Run(options),
        "tour" => UiTour.Run(options),
        "check" => Checks.Run(options),
        "soak" => Soak.Run(options),
        "gif" => Recording.Run(options),
        "real" => RealDemo.Run(options),
        _ => Help(),
    };
}
catch (Exception e)
{
    Console.Error.WriteLine("FAILED: " + e);
    return 2;
}

static int Shot(Options o)
{
    nint hwnd = Finder.Window(o.Get("title", ""), o.Get("process", "ShareShield"));
    using var viewer = new Viewer(hwnd);
    viewer.SavePng(o.Get("out", "shot.png"));
    return 0;
}

static int Help()
{
    Console.WriteLine("""
        StageLab: artificial windows and tests for ShareShield.
          measure [--seconds 20]                         delay, frame rate and processor use
          browser [--seconds 15]                         shares the covered stage through getDisplayMedia
          leak    [--frames 10000] [--seed 1] [--sabotage true]
          leak    --exe ShareShield.exe                  the same with the finished program
          soak    --exe ShareShield.exe [--minutes 120]  memory and processor use over a long time
          check   --exe ShareShield.exe [--only "menus"] behaviour of the finished program
          tour    --exe ShareShield.exe --out folder     walks through every view and saves pictures
          shot    --title T --out file.png
        """);
    return 1;
}
