using ThermalEngine.Models;
using ThermalEngine.Services;

namespace SpecSynthAI.Commands;

public class ThermalEngineConnectionTest
{
    public static void Test()
    {
        var calculator = new ThermalCalculator();

        var layers = new List<ThermalLayer>
        {
            new()
            {
                LayerName = "Brick",
                ThicknessMm = 200,
                ThermalConductivityWmK = 0.72
            }
        };

        double uValue = calculator.CalculateUValue(layers);

        System.Diagnostics.Debug.WriteLine(
            $"Thermal Engine Connected. U-value: {uValue:F4}");
    }
}