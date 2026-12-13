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

        private string AddedSide() => _addedOnExterior ? "exterior" : "room";

        /// <summary>Stage mode: add a layer when there is nothing to replace (see class summary).</summary>
        private void MaybeAddInsulationLayer()
        {
            if (_classicMode || _optWall == null) return;
            bool onlyLayer = _optLayer is int o && OptimiseBaseline.IsOnlyLayer(_optWall, o);
            if (onlyLayer || !OptimiseBaseline.HasInsulationZone(_optWall.Layers)) AddInsulationLayer();
        }

        private void AddInsulationLayer()
        {
            if (_optWall == null || _addedLayer != null) return;
            int order = (_optWall.Layers.Count == 0 ? 0 : _optWall.Layers.Max(l => l.LayerOrder)) + 1;
            _addedOnExterior = _optWallFunction != "Interior";
            var layer = new BaselineAssemblyLayer { LayerOrder = order, MaterialName = AddedLayerName, ThicknessMm = 60, ConductivitySource = "added by SpecSynth" };
            // drawn on the side it goes (layer 1 = exterior face in Revit); its order number stays unique so Revit layers keep theirs
            if (_addedOnExterior) _optWall.Layers.Insert(0, layer); else _optWall.Layers.Add(layer);
            _addedLayer = order;
            _optLayer = order;
            _optLayerReason = $"There is no insulation layer to improve, so a new one is added on the {AddedSide()} side; the existing layers stay.";
        }

        private void RemoveAddedLayer()
        {
            if (_optWall != null && _addedLayer is int a) _optWall.Layers.RemoveAll(l => l.LayerOrder == a);
            bool wasOn = _optLayer == _addedLayer;
            _addedLayer = null;
            if (wasOn && _optWall != null) (_optLayer, _optLayerReason) = OptimiseBaseline.RecommendLayer(_optWall.Layers);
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
