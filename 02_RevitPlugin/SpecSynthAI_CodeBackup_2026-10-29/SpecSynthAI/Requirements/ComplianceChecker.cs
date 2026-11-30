using SpecSynthAI.Models;

namespace SpecSynthAI.Requirements
{
    public class ComplianceChecker
    {
        public static string CheckThermalConductivity(
        Product product,
        ProjectRequirement requirement)
        {
            if (product.ThermalConductivityWmK <= 0)
            {
                return "CANNOT VERIFY";
            }

        if (product.ThermalConductivityWmK
            <= requirement.MaximumAllowedValue)
            {
                return "PASS";
            }

            return "FAIL";
        }
    }
}
