using SpecSynthAI.Services;

using System.Threading.Tasks;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// Which clustering the cluster map and the "similar walls" card show (2026-12-05).
    /// "v3.1" (default): the two-track clustering on catalogue v3.1 (backend /api/cluster-map-v31): real walls in
    /// reference-library groups (not clustered), computed walls in their own PRELIMINARY clusters.
    /// "Team v3.0": the team's original K-Means map (/api/cluster-map), unchanged, kept as the old route.
    /// When the backend has no v3.1 route (older backend) the team map is shown and the pane says so.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private const string SourceV31 = "v3.1 two-track";
        private const string SourceTeam = "Team v3.0";
        private string _clusterSource = SourceV31;
        private bool _v31Missing;

        private async Task<ClusterMapData?> ClusterMapForSourceAsync()
        {
            if (_clusterSource == SourceV31)
            {
                ClusterMapData? m = await AssemblyDetailClient.GetClusterMapV31Async();
                _v31Missing = m == null;
                if (m != null) return m;
            }
            return await AssemblyDetailClient.GetClusterMapAsync();
        }

        private bool ShowingV31 => _clusterSource == SourceV31 && !_v31Missing;

        /// <summary>A product-search result (team engine assembly_class "PRODUCT"): its u_value_W_m2K field holds λ, W/(m·K).</summary>
        private static bool IsProduct(AiAssemblyMatch a) => string.Equals(a.AssemblyClass, "PRODUCT", System.StringComparison.OrdinalIgnoreCase);

        private static bool IsRealGroup(CatalogueCluster c) => c.Label.StartsWith("Real walls", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Short code for a group: R0.. real-wall groups, W0.. computed clusters (v3.1); C0.. team clusters.</summary>
        private static string ClusterCode(ClusterMapData map, int id, bool v31)
        {
            if (!v31) return $"C{id}";
            CatalogueCluster? c = map.Clusters.Find(x => x.Id == id);
            if (c != null && IsRealGroup(c)) return $"R{id}";
            return $"W{id - map.Clusters.FindAll(IsRealGroup).Count}";
        }
    }
}
