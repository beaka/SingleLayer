using SingleLayer.Core;
using Xunit;

namespace SingleLayer.Core.Tests;

public class GCodeExporterTests
{
    [Fact]
    public void ExportIsolationGCode_GeneratesValidLoopsAndMatchingDrillFile()
    {
        var project = new SingleSidedEtchTemplate().CreateProject();
        project.AddComponent(new SolderPad(new Point2D(100, 100)));
        project.AddComponent(new CopperTrace(new Point2D(100, 100), new Point2D(200, 100), Size.Mm(1.2)));

        string etchPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}_etch.nc");
        string drillPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid()}_drill.nc");

        try
        {
            GCodeExporter.ExportIsolationGCode(project, etchPath, new GCodeExportOptions(), drillPath);

            Assert.True(File.Exists(etchPath));
            Assert.True(File.Exists(drillPath));

            string etchGCode = File.ReadAllText(etchPath);
            string drillGCode = File.ReadAllText(drillPath);

            Assert.Contains("G21", etchGCode);
            Assert.Contains("G1 Z-0.080", etchGCode);
            Assert.Contains("G1 X", etchGCode);
            Assert.Contains("Total Holes: 1", drillGCode);
            Assert.Contains("G1 Z-1.800", drillGCode);
        }
        finally
        {
            if (File.Exists(etchPath)) File.Delete(etchPath);
            if (File.Exists(drillPath)) File.Delete(drillPath);
        }
    }
}

