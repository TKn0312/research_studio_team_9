using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Services;

using System.Linq;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// "Add insulation" instead of "replace a layer" (2026-12-09, found in Revit: a one-layer 150 mm block wall was
    /// replaced by 40 mm of blown glass wool). When a wall has no insulation, stud/cavity or air layer (a solid block,
    /// concrete or brick wall, or a single-layer type), the 3-stage Assistant adds a NEW layer for the options instead:
    /// on the exterior face of exterior walls, on the room face of other walls. The existing layers stay as they are.
    /// The new layer is a placeholder in the pane's copy of the wall only (λ unknown, 60 mm): the optimiser and the
    /// U rule replace it like any other layer, so their numbers are wall + insulation. "Create wall type" inserts it
    /// into the duplicated type. Classic steps never see it (removed when the classic view opens).
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private const string AddedLayerName = "+ New insulation layer";
        private int? _addedLayer;
        private bool _addedOnExterior = true;

        private bool IsAddedLayer(int? order) => order != null && order == _addedLayer;

        /// <summary>
        /// 2026-12-14 (core + finish walls as one wall): a layer of a finish wall on the core's face. Shown and counted
        /// in the U-value, but never the layer the options change (Create changes only the core wall type).
        /// </summary>
        private bool IsAttachedLayer(int? order) =>
            order is int o && !IsAddedLayer(o) && _optPick is { CoreLayerCount: >= 0 } p &&
            (o < p.CoreFirstLayer || o >= p.CoreFirstLayer + p.CoreLayerCount);

        /// <summary>The wall's own layers (and SpecSynth's added one), without the finish walls'.</summary>
        private BaselineAssemblyContext OwnLayers() =>
            new() { AssemblyName = _optWall?.AssemblyName ?? "", Layers = _optWall?.Layers.Where(l => !IsAttachedLayer(l.LayerOrder)).ToList() ?? new() };

        /// <summary>Revit layer index (0-based, in the core wall type) of a layer order number of the pane's wall.</summary>
        private int RevitLayerIndex(int order) => order - (_optPick is { CoreLayerCount: >= 0 } p ? p.CoreFirstLayer : 1);

        private string AddedSide() => _addedOnExterior ? "exterior" : "room";

        /// <summary>Stage mode: add a layer when there is nothing to replace (see class summary).</summary>
        private void MaybeAddInsulationLayer()
        {
            if (_classicMode || _optWall == null) return;
            BaselineAssemblyContext own = OwnLayers();   // 2026-12-14: finish walls' layers don't count here
            bool onlyLayer = _optLayer is int o && OptimiseBaseline.IsOnlyLayer(own, o);
            if (onlyLayer || !OptimiseBaseline.HasInsulationZone(own.Layers)) AddInsulationLayer();
        }

        private void AddInsulationLayer()
        {
            if (_optWall == null || _addedLayer != null) return;
            int order = (_optWall.Layers.Count == 0 ? 0 : _optWall.Layers.Max(l => l.LayerOrder)) + 1;
            _addedOnExterior = _optWallFunction != "Interior";
            var layer = new BaselineAssemblyLayer { LayerOrder = order, MaterialName = AddedLayerName, ThicknessMm = 60, ConductivitySource = "added by SpecSynth" };
            // drawn on the side it goes (layer 1 = exterior face in Revit); its order number stays unique so Revit layers keep theirs
            // 2026-12-14 (user: "insulation should be between 2: finish layer and 3: concrete"): with finish walls on the
            // core's faces, the new layer goes on the core's own face (where "Create wall type" puts it), inside the finish
            // walls: before the core's first layer on the exterior side, after its last layer on the room side.
            int first = _optWall.Layers.FindIndex(l => !IsAttachedLayer(l.LayerOrder));
            int last = _optWall.Layers.FindLastIndex(l => !IsAttachedLayer(l.LayerOrder));
            if (_addedOnExterior) _optWall.Layers.Insert(first < 0 ? 0 : first, layer);
            else _optWall.Layers.Insert(last < 0 ? _optWall.Layers.Count : last + 1, layer);
            _addedLayer = order;
            _optLayer = order;
            _optLayerReason = $"There is no insulation layer to improve, so a new one is added on the {AddedSide()} side; the existing layers stay.";
        }

        private void RemoveAddedLayer()
        {
            if (_optWall != null && _addedLayer is int a) _optWall.Layers.RemoveAll(l => l.LayerOrder == a);
            bool wasOn = _optLayer == _addedLayer;
            _addedLayer = null;
            if (wasOn && _optWall != null) (_optLayer, _optLayerReason) = OptimiseBaseline.RecommendLayer(OwnLayers().Layers);
        }

        /// <summary>"in layer 2 instead of X" or "added on the exterior side" (option list sub-lines).</summary>
        private string LayerChangeText(int order)
        {
            if (IsAddedLayer(order)) return $"added on the {AddedSide()} side, your layers stay";
            string replaced = _optWall?.Layers.FirstOrDefault(l => l.LayerOrder == order)?.MaterialName ?? "the layer";
            return $"in layer {order} instead of {replaced}";
        }
    }
}
