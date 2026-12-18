"""
Genera Assets/Art/Ocean/Shaders/WaterSurface.shadergraph (URP Unlit, transparente, dos caras).

El grafo es editable en el editor de Shader Graph: propiedades del material -> nodos Custom Function
(WaterSurface.hlsl) -> bloques Vertex Position y Fragment Base Color/Alpha.
Uso: python Tools/Ocean/make_water_shadergraph.py
"""
import json
import os
import uuid

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Ocean", "Shaders")
HLSL_GUID = "7c2a9e4d5b1f4e8a9d3c6b0a1e2f3d4c"

objs = []


def new_id():
    return uuid.uuid4().hex


def add(o):
    objs.append(o)
    return o


def draw(x, y, w=200.0, h=120.0):
    return {"m_Expanded": True, "m_Position": {"serializedVersion": "2", "x": x, "y": y, "width": w, "height": h}}


def node_base(type_, name, x, y, slots, **extra):
    o = {"m_SGVersion": 0, "m_Type": type_, "m_ObjectId": new_id(), "m_Group": {"m_Id": ""}, "m_Name": name,
         "m_DrawState": draw(x, y), "m_Slots": [{"m_Id": s["m_ObjectId"]} for s in slots], "synonyms": [],
         "m_Precision": 0, "m_PreviewExpanded": False, "m_DismissedVersion": 0, "m_PreviewMode": 0,
         "m_CustomColors": {"m_SerializableColors": []}}
    o.update(extra)
    return add(o)


def v1_slot(sid, name, out, stage=3, value=0.0, shader_name=None):
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Vector1MaterialSlot", "m_ObjectId": new_id(),
                "m_Id": sid, "m_DisplayName": name, "m_SlotType": 1 if out else 0, "m_Hidden": False,
                "m_ShaderOutputName": shader_name or name, "m_StageCapability": stage, "m_Value": value,
                "m_DefaultValue": value, "m_Labels": [], "m_LiteralMode": False})


def v3_slot(sid, name, out, stage=3, shader_name=None):
    z = {"x": 0.0, "y": 0.0, "z": 0.0}
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Vector3MaterialSlot", "m_ObjectId": new_id(),
                "m_Id": sid, "m_DisplayName": name, "m_SlotType": 1 if out else 0, "m_Hidden": False,
                "m_ShaderOutputName": shader_name or name, "m_StageCapability": stage, "m_Value": dict(z),
                "m_DefaultValue": dict(z), "m_Labels": []})


def v4_slot(sid, name, out, stage=3, shader_name=None):
    z = {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0}
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Vector4MaterialSlot", "m_ObjectId": new_id(),
                "m_Id": sid, "m_DisplayName": name, "m_SlotType": 1 if out else 0, "m_Hidden": False,
                "m_ShaderOutputName": shader_name or name, "m_StageCapability": stage, "m_Value": dict(z),
                "m_DefaultValue": dict(z), "m_Labels": []})


def prop_common(name, ref):
    return {"m_Guid": {"m_GuidSerialized": str(uuid.uuid4())}, "promotedFromAssetID": "", "promotedFromCategoryName": "",
            "promotedOrdering": -1, "m_Name": name, "m_DefaultRefNameVersion": 1, "m_RefNameGeneratedByDisplayName": name,
            "m_DefaultReferenceName": ref, "m_OverrideReferenceName": "", "m_GeneratePropertyBlock": True,
            "m_UseCustomSlotLabel": False, "m_CustomSlotLabel": "", "m_DismissedVersion": 0, "m_Precision": 0,
            "overrideHLSLDeclaration": False, "hlslDeclarationOverride": 0, "m_Hidden": False,
            "m_PerRendererData": False, "m_customAttributes": []}


def color_prop(name, ref, rgba, hdr):
    o = {"m_SGVersion": 3, "m_Type": "UnityEditor.ShaderGraph.Internal.ColorShaderProperty", "m_ObjectId": new_id()}
    o.update(prop_common(name, ref))
    o.update({"m_Value": dict(zip("rgba", rgba)), "isMainColor": False, "m_ColorMode": 1 if hdr else 0})
    return add(o)


def float_prop(name, ref, value, slider=None):
    o = {"m_SGVersion": 1, "m_Type": "UnityEditor.ShaderGraph.Internal.Vector1ShaderProperty", "m_ObjectId": new_id()}
    o.update(prop_common(name, ref))
    o.update({"m_Value": value, "m_FloatType": 1 if slider else 0, "m_LiteralFloatMode": False,
              "m_RangeValues": {"x": slider[0], "y": slider[1]} if slider else {"x": 0.0, "y": 1.0},
              "m_SliderType": 0, "m_SliderPower": 3.0, "m_EnumType": 0, "m_CSharpEnumString": "",
              "m_EnumNames": ["Default"], "m_EnumValues": [0]})
    return add(o)


def property_node(prop, x, y, is_color):
    slot = (v4_slot if is_color else v1_slot)(0, prop["m_Name"], True, shader_name="Out")
    return node_base("UnityEditor.ShaderGraph.PropertyNode", "Property", x, y, [slot],
                     m_Property={"m_Id": prop["m_ObjectId"]}), slot


edges = []


def link(out_node, out_slot, in_node, in_slot):
    edges.append({"m_OutputSlot": {"m_Node": {"m_Id": out_node["m_ObjectId"]}, "m_SlotId": out_slot["m_Id"]},
                  "m_InputSlot": {"m_Node": {"m_Id": in_node["m_ObjectId"]}, "m_SlotId": in_slot["m_Id"]}})


def custom_function(name, fn, inputs, outputs, x, y):
    slots = []
    sid = 0
    ins, outs = {}, {}
    for nm, kind in inputs:
        s = {"v1": v1_slot, "v3": v3_slot, "v4": v4_slot}[kind](sid, nm, False)
        ins[nm] = s
        slots.append(s)
        sid += 1
    for nm, kind in outputs:
        s = {"v1": v1_slot, "v3": v3_slot, "v4": v4_slot}[kind](sid, nm, True)
        outs[nm] = s
        slots.append(s)
        sid += 1
    n = node_base("UnityEditor.ShaderGraph.CustomFunctionNode", name, x, y, slots,
                  m_SourceType=0, m_FunctionName=fn, m_FunctionSource=HLSL_GUID,
                  m_FunctionSourceUsePragmas=True, m_FunctionBody="")
    n["m_SGVersion"] = 1
    n["synonyms"] = ["code", "HLSL"]
    n["m_DrawState"] = draw(x, y, 320.0, 300.0)
    return n, ins, outs


def position_node(space, x, y):
    slot = v3_slot(0, "Out", True, shader_name="Out")
    n = node_base("UnityEditor.ShaderGraph.PositionNode", "Position", x, y, [slot], m_Space=space, m_PositionSource=0)
    n["m_SGVersion"] = 1
    n["synonyms"] = ["location"]
    n["m_Precision"] = 1
    return n, slot


def block(descriptor, slot):
    return node_base("UnityEditor.ShaderGraph.BlockNode", descriptor, 0.0, 0.0, [slot], m_SerializedDescriptor=descriptor)


def block_slot(type_, name, shader_name, stage, value, extra):
    o = {"m_SGVersion": 0, "m_Type": type_, "m_ObjectId": new_id(), "m_Id": 0, "m_DisplayName": name, "m_SlotType": 0,
         "m_Hidden": False, "m_ShaderOutputName": shader_name, "m_StageCapability": stage, "m_Value": value,
         "m_DefaultValue": value, "m_Labels": []}
    o.update(extra)
    return add(o)


def main():
    zero3 = {"x": 0.0, "y": 0.0, "z": 0.0}
    # --- Propiedades del material
    p_shallow = color_prop("Shallow Color", "_ShallowColor", [0.55, 1.05, 1.1, 1.0], True)
    p_deep = color_prop("Deep Color", "_DeepColor", [0.02, 0.16, 0.24, 1.0], False)
    p_high = color_prop("Highlight Color", "_HighlightColor", [1.2, 1.25, 1.15, 1.0], True)
    p_amp = float_prop("Wave Amplitude", "_WaveAmplitude", 0.35)
    p_len = float_prop("Wave Length", "_WaveLength", 14.0)
    p_speed = float_prop("Wave Speed", "_WaveSpeed", 0.8)
    p_norm = float_prop("Normal Strength", "_NormalStrength", 0.9)
    p_op = float_prop("Opacity", "_Opacity", 0.92, slider=(0.0, 1.0))
    props = [p_shallow, p_deep, p_high, p_amp, p_len, p_speed, p_norm, p_op]

    # --- Nodos
    nodes = []
    pn = {}
    for i, p in enumerate(props):
        is_color = "ColorShaderProperty" in p["m_Type"]
        n, s = property_node(p, -900.0, -300.0 + i * 60.0, is_color)
        pn[p["m_DefaultReferenceName"]] = (n, s)
        nodes.append(n)

    pos_os, pos_os_slot = position_node(0, -900.0, -620.0)
    pos_ws, pos_ws_slot = position_node(2, -900.0, -400.0)
    nodes += [pos_os, pos_ws]

    vert, vin, vout = custom_function("WaterVertex (Custom Function)", "WaterVertex",
                                      [("PositionOS", "v3"), ("Amplitude", "v1"), ("Wavelength", "v1"), ("Speed", "v1")],
                                      [("OutPositionOS", "v3")], -450.0, -650.0)
    frag, fin, fout = custom_function("WaterSurface (Custom Function)", "WaterSurface",
                                      [("PositionWS", "v3"), ("ShallowColor", "v4"), ("DeepColor", "v4"),
                                       ("HighlightColor", "v4"), ("Amplitude", "v1"), ("Wavelength", "v1"),
                                       ("Speed", "v1"), ("NormalStrength", "v1"), ("Opacity", "v1")],
                                      [("Color", "v3"), ("Alpha", "v1")], -450.0, -250.0)
    nodes += [vert, frag]

    link(pos_os, pos_os_slot, vert, vin["PositionOS"])
    link(*pn["_WaveAmplitude"], vert, vin["Amplitude"])
    link(*pn["_WaveLength"], vert, vin["Wavelength"])
    link(*pn["_WaveSpeed"], vert, vin["Speed"])

    link(pos_ws, pos_ws_slot, frag, fin["PositionWS"])
    for ref, slot in (("_ShallowColor", "ShallowColor"), ("_DeepColor", "DeepColor"), ("_HighlightColor", "HighlightColor"),
                      ("_WaveAmplitude", "Amplitude"), ("_WaveLength", "Wavelength"), ("_WaveSpeed", "Speed"),
                      ("_NormalStrength", "NormalStrength"), ("_Opacity", "Opacity")):
        link(*pn[ref], frag, fin[slot])

    # --- Bloques del master stack
    b_pos_slot = block_slot("UnityEditor.ShaderGraph.PositionMaterialSlot", "Position", "Position", 1, dict(zero3), {"m_Space": 0})
    b_nrm_slot = block_slot("UnityEditor.ShaderGraph.NormalMaterialSlot", "Normal", "Normal", 1, dict(zero3), {"m_Space": 0})
    b_tan_slot = block_slot("UnityEditor.ShaderGraph.TangentMaterialSlot", "Tangent", "Tangent", 1, dict(zero3), {"m_Space": 0})
    b_col_slot = block_slot("UnityEditor.ShaderGraph.ColorRGBMaterialSlot", "Base Color", "BaseColor", 2,
                            {"x": 0.5, "y": 0.5, "z": 0.5},
                            {"m_ColorMode": 0, "m_DefaultColor": {"r": 0.5, "g": 0.5, "b": 0.5, "a": 1.0}})
    b_a_slot = block_slot("UnityEditor.ShaderGraph.Vector1MaterialSlot", "Alpha", "Alpha", 2, 1.0, {"m_LiteralMode": False})
    b_pos = block("VertexDescription.Position", b_pos_slot)
    b_nrm = block("VertexDescription.Normal", b_nrm_slot)
    b_tan = block("VertexDescription.Tangent", b_tan_slot)
    b_col = block("SurfaceDescription.BaseColor", b_col_slot)
    b_a = block("SurfaceDescription.Alpha", b_a_slot)
    nodes += [b_pos, b_nrm, b_tan, b_col, b_a]

    link(vert, vout["OutPositionOS"], b_pos, b_pos_slot)
    link(frag, fout["Color"], b_col, b_col_slot)
    link(frag, fout["Alpha"], b_a, b_a_slot)

    # --- Target URP Unlit: transparente, alfa, ambas caras, sin sombras
    sub = add({"m_SGVersion": 2, "m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalUnlitSubTarget",
               "m_ObjectId": new_id(), "m_KeepLightingVariants": False, "m_DefaultDecalBlending": True, "m_DefaultSSAO": True})
    target = add({"m_SGVersion": 1, "m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget",
                  "m_ObjectId": new_id(), "m_Datas": [], "m_ActiveSubTarget": {"m_Id": sub["m_ObjectId"]},
                  "m_AllowMaterialOverride": False, "m_SurfaceType": 1, "m_ZTestMode": 4, "m_ZWriteControl": 0,
                  "m_AlphaMode": 0, "m_RenderFace": 0, "m_AlphaClip": False, "m_CastShadows": False,
                  "m_ReceiveShadows": False, "m_DisableTint": False, "m_Sort3DAs2DCompatible": False,
                  "m_AdditionalMotionVectorMode": 0, "m_AlembicMotionVectors": False, "m_SupportsLODCrossFade": False,
                  "m_CustomEditorGUI": "", "m_SupportVFX": False})
    category = add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.CategoryData", "m_ObjectId": new_id(),
                    "m_Name": "", "m_ChildObjectList": [{"m_Id": p["m_ObjectId"]} for p in props]})

    graph = {"m_SGVersion": 3, "m_Type": "UnityEditor.ShaderGraph.GraphData", "m_ObjectId": new_id(),
             "m_Properties": [{"m_Id": p["m_ObjectId"]} for p in props], "m_Keywords": [], "m_Dropdowns": [],
             "m_CategoryData": [{"m_Id": category["m_ObjectId"]}],
             "m_Nodes": [{"m_Id": n["m_ObjectId"]} for n in nodes], "m_GroupDatas": [], "m_StickyNoteDatas": [],
             "m_Edges": edges,
             "m_VertexContext": {"m_Position": {"x": 0.0, "y": -650.0},
                                 "m_Blocks": [{"m_Id": b["m_ObjectId"]} for b in (b_pos, b_nrm, b_tan)]},
             "m_FragmentContext": {"m_Position": {"x": 0.0, "y": -250.0},
                                   "m_Blocks": [{"m_Id": b["m_ObjectId"]} for b in (b_col, b_a)]},
             "m_PreviewData": {"serializedMesh": {"m_SerializedMesh": "{\"mesh\":{\"instanceID\":0}}", "m_Guid": ""},
                               "preventRotation": False},
             "m_Path": "Cardumen", "m_GraphPrecision": 1, "m_PreviewMode": 2, "m_OutputNode": {"m_Id": ""},
             "m_SubDatas": [], "m_ActiveTargets": [{"m_Id": target["m_ObjectId"]}]}

    os.makedirs(OUT_DIR, exist_ok=True)
    with open(os.path.join(OUT_DIR, "WaterSurface.shadergraph"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n\n".join(json.dumps(o, indent=4) for o in [graph] + objs))
        f.write("\n")
    meta = os.path.join(OUT_DIR, "WaterSurface.hlsl.meta")
    if not os.path.exists(meta):
        with open(meta, "w", encoding="utf-8", newline="\n") as f:
            f.write("fileFormatVersion: 2\nguid: %s\nShaderIncludeImporter:\n  externalObjects: {}\n"
                    "  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % HLSL_GUID)
    print("ok", len(objs) + 1, "objects")


if __name__ == "__main__":
    main()
