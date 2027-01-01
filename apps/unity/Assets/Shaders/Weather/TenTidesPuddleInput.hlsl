// LitInput của URP + 8 thuộc tính phong hoá _TT_* đặt TRONG CBUFFER UnityPerMaterial để SRP Batcher gom được hộp/công trình
// (thuộc tính vật liệu nằm ngoài CBUFFER làm cả shader rơi về đường vẽ thường, mỗi lượt vẽ đổi vật liệu một lần).
// LitInput không có móc thêm biến: mượn macro UNITY_TEXTURE_STREAMING_DEBUG_VARS nằm cuối CBUFFER đó (4 float4 gốc giữ nguyên).
// MỌI pass của PuddleLit phải include tệp này, lệch bố cục một pass là mất SRP Batcher. Đổi phiên bản URP thì xem lại.
#ifndef TENTIDES_PUDDLE_INPUT_INCLUDED
#define TENTIDES_PUDDLE_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"
#undef UNITY_TEXTURE_STREAMING_DEBUG_VARS
#define UNITY_TEXTURE_STREAMING_DEBUG_VARS           \
    float4 unity_MipmapStreaming_DebugTex_ST;        \
    float4 unity_MipmapStreaming_DebugTex_TexelSize; \
    float4 unity_MipmapStreaming_DebugTex_MipInfo;   \
    float4 unity_MipmapStreaming_DebugTex_StreamInfo; \
    float _TT_PuddleAccept;                          \
    half _TT_DirtStrength;                           \
    half _TT_DirtHeight;                             \
    half _TT_StreakStrength;                         \
    half _TT_MossStrength;                           \
    half _TT_MacroStrength;                          \
    half _TT_EdgeWear;                               \
    half _TT_RoofWeather;

#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"

#endif
