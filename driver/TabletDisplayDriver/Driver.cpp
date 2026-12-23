// TabletDisplay 가상 디스플레이 드라이버 (IddCx, UMDF2)
// 목적: Windows에 2944x1840@144Hz 가상 모니터 1개를 광고해 "확장" 화면을 만든다.
// 실제 화면 전송은 TabletDisplay.Server(DXGI 캡처)가 담당하므로, 이 드라이버는
// 스왑체인을 받아 프레임을 버리는 최소 구현이다.
//
// 주의: 이 소스는 WDK/IddCx 헤더가 있는 Windows + Visual Studio 환경에서만 컴파일된다.
// 작성 환경(Linux)에서는 컴파일 검증을 하지 못했다. Microsoft IddCx 샘플
// (IndirectDisplayDriverSample)의 구조를 따랐으며, 빌드 시 샘플과 대조해
// 콜백 시그니처 차이를 조정해야 할 수 있다.
#include <windows.h>
#include <wdf.h>
#include <IddCx.h>
#include <dxgi1_5.h>
#include <d3d11_2.h>
#include <wrl.h>
#include <memory>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

// 광고할 모드: 샤오신 패드 프로 12.7 네이티브 + 폴백 해상도
struct Mode { UINT Width; UINT Height; UINT RefreshHz; };
constexpr Mode kModes[] = {
    {2944, 1840, 144},
    {2944, 1840, 120},
    {2944, 1840, 60},
    {2560, 1600, 120},
    {1920, 1200, 60},
};

struct DeviceContext {
    IDDCX_ADAPTER Adapter = nullptr;
    IDDCX_MONITOR Monitor = nullptr;
    HANDLE SwapChainThread = nullptr;
    volatile bool StopThread = false;
};

WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(DeviceContext, GetDeviceContext)

IDDCX_MONITOR_MODE MakeMode(const Mode& m)
{
    IDDCX_MONITOR_MODE mode = {};
    mode.Size = sizeof(mode);
    mode.Origin = IDDCX_MONITOR_MODE_ORIGIN_DRIVER;
    auto& signal = mode.MonitorVideoSignalInfo;
    signal.Size = sizeof(signal);
    signal.ActiveSize.cx = static_cast<LONG>(m.Width);
    signal.ActiveSize.cy = static_cast<LONG>(m.Height);
    signal.TotalSize = signal.ActiveSize;
    signal.VSyncFreq.Numerator = m.RefreshHz;
    signal.VSyncFreq.Denominator = 1;
    signal.HSyncFreq.Numerator = m.RefreshHz * m.Height;
    signal.HSyncFreq.Denominator = 1;
    signal.PixelRate = static_cast<UINT64>(m.Width) * m.Height * m.RefreshHz;
    signal.ScanLineOrdering = DISPLAYCONFIG_SCANLINE_ORDERING_PROGRESSIVE;
    return mode;
}

DWORD WINAPI SwapChainThreadProc(LPVOID param)
{
    // 스왑체인 프레임을 계속 받아 버린다. 캡처는 서버가 Desktop Duplication으로 수행.
    auto* swapChain = static_cast<IDXGISwapChain1*>(param);
    HANDLE frameEvent = nullptr;
    // TODO(빌드 환경에서 검증): IddCxSwapChainGetDevice / 프레임 이벤트 대기로 교체.
    // 최소 구현에서는 프레젠트만 비워 데스크톱 합성이 막히지 않게 한다.
    while (true) {
        ComPtr<IDXGISurface1> surface;
        // 실제 프레임 획득 API는 IddCx 버전에 따라 다르므로 샘플 참조.
        Sleep(16);
        if (!swapChain) break;
    }
    if (frameEvent) CloseHandle(frameEvent);
    return 0;
}

NTSTATUS EvtIddCxAdapterInitFinished(IDDCX_ADAPTER adapter, const IDARG_IN_ADAPTER_INIT_FINISHED* args)
{
    if (!NT_SUCCESS(args->AdapterInitStatus)) return args->AdapterInitStatus;

    // 모니터 1개 생성
    IDDCX_MONITOR_INFO monitorInfo = {};
    monitorInfo.Size = sizeof(monitorInfo);
    monitorInfo.MonitorType = DISPLAYCONFIG_OUTPUT_TECHNOLOGY_HDMI;
    monitorInfo.ConnectorIndex = 0;
    // EDID 없이 드라이버 모드만 광고 (MonitorDescription 비움)
    IDARG_IN_MONITORCREATE create = {};
    create.Object = adapter;
    create.pMonitorInfo = &monitorInfo;
    IDARG_OUT_MONITORCREATE created = {};
    NTSTATUS status = IddCxMonitorCreate(adapter, &create, &created);
    if (!NT_SUCCESS(status)) return status;
    return IddCxMonitorArrival(created.MonitorObject);
}

NTSTATUS EvtIddCxParseMonitorDescription(const IDARG_IN_PARSEMONITORDESCRIPTION* args,
                                         IDARG_OUT_PARSEMONITORDESCRIPTION* out)
{
    // EDID를 쓰지 않으므로 기본 모드만 반환
    out->MonitorModeBufferOutputCount = static_cast<UINT>(std::size(kModes));
    if (args->MonitorModeBufferInputCount >= std::size(kModes)) {
        for (size_t i = 0; i < std::size(kModes); i++)
            args->pMonitorModes[i] = MakeMode(kModes[i]);
    }
    out->PreferredMonitorModeIdx = 0;
    return STATUS_SUCCESS;
}

NTSTATUS EvtIddCxMonitorGetDefaultDescriptionModes(const IDARG_IN_GETDEFAULTDESCRIPTIONMODES* args,
                                                   IDARG_OUT_GETDEFAULTDESCRIPTIONMODES* out)
{
    out->DefaultMonitorModeBufferOutputCount = static_cast<UINT>(std::size(kModes));
    if (args->DefaultMonitorModeBufferInputCount >= std::size(kModes)) {
        for (size_t i = 0; i < std::size(kModes); i++)
            args->pDefaultMonitorModes[i] = MakeMode(kModes[i]);
    }
    out->PreferredMonitorModeIdx = 0;
    return STATUS_SUCCESS;
}

NTSTATUS EvtIddCxMonitorQueryTargetModes(const IDARG_IN_QUERYTARGETMODES* args,
                                         IDARG_OUT_QUERYTARGETMODES* out)
{
    out->TargetModeBufferOutputCount = static_cast<UINT>(std::size(kModes));
    if (args->TargetModeBufferInputCount >= std::size(kModes)) {
        for (size_t i = 0; i < std::size(kModes); i++) {
            auto& target = args->pTargetModes[i];
            target.Size = sizeof(target);
            auto mode = MakeMode(kModes[i]);
            target.TargetVideoSignalInfo = mode.MonitorVideoSignalInfo;
            target.TargetVideoSignalInfo.Size = sizeof(target.TargetVideoSignalInfo);
        }
    }
    return STATUS_SUCCESS;
}

NTSTATUS EvtIddCxMonitorAssignSwapChain(IDDCX_MONITOR, const IDARG_IN_SETSWAPCHAIN* args)
{
    // TODO: args->hSwapChain으로 프레임 수신 스레드 시작 (샘플의 SwapChainProcessor 참조)
    (void)args;
    return STATUS_SUCCESS;
}

NTSTATUS EvtIddCxMonitorUnassignSwapChain(IDDCX_MONITOR)
{
    return STATUS_SUCCESS;
}

NTSTATUS EvtDeviceAdd(WDFDRIVER, PWDFDEVICE_INIT deviceInit)
{
    IDD_CX_CLIENT_CONFIG config;
    IDD_CX_CLIENT_CONFIG_INIT(&config);
    config.EvtIddCxAdapterInitFinished = EvtIddCxAdapterInitFinished;
    config.EvtIddCxParseMonitorDescription = EvtIddCxParseMonitorDescription;
    config.EvtIddCxMonitorGetDefaultDescriptionModes = EvtIddCxMonitorGetDefaultDescriptionModes;
    config.EvtIddCxMonitorQueryTargetModes = EvtIddCxMonitorQueryTargetModes;
    config.EvtIddCxMonitorAssignSwapChain = EvtIddCxMonitorAssignSwapChain;
    config.EvtIddCxMonitorUnassignSwapChain = EvtIddCxMonitorUnassignSwapChain;

    NTSTATUS status = IddCxDeviceInitConfig(deviceInit, &config);
    if (!NT_SUCCESS(status)) return status;

    WDF_OBJECT_ATTRIBUTES attributes;
    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attributes, DeviceContext);
    WDFDEVICE device = nullptr;
    status = WdfDeviceCreate(&deviceInit, &attributes, &device);
    if (!NT_SUCCESS(status)) return status;

    status = IddCxDeviceInitialize(device);
    if (!NT_SUCCESS(status)) return status;

    // 어댑터 초기화 시작
    IDDCX_ADAPTER_CAPS caps = {};
    caps.Size = sizeof(caps);
    caps.MaxMonitorsSupported = 1;
    caps.EndPointDiagnostics.Size = sizeof(caps.EndPointDiagnostics);
    caps.EndPointDiagnostics.GammaSupport = IDDCX_FEATURE_IMPLEMENTATION_NONE;
    caps.EndPointDiagnostics.TransmissionType = IDDCX_TRANSMISSION_TYPE_WIRED_OTHER;
    caps.EndPointDiagnostics.pEndPointFriendlyName = L"TabletDisplay Virtual Monitor";
    caps.EndPointDiagnostics.pEndPointManufacturerName = L"TabletDisplay";
    caps.EndPointDiagnostics.pEndPointModelName = L"Xiaoxin Pad Pro 12.7 (virtual)";

    IDARG_IN_ADAPTER_INIT init = {};
    init.WdfDevice = device;
    init.pCaps = &caps;
    IDARG_OUT_ADAPTER_INIT initOut = {};
    return IddCxAdapterInitAsync(&init, &initOut);
}

} // namespace

extern "C" NTSTATUS DriverEntry(PDRIVER_OBJECT driverObject, PUNICODE_STRING registryPath)
{
    WDF_DRIVER_CONFIG config;
    WDF_DRIVER_CONFIG_INIT(&config, EvtDeviceAdd);
    config.DriverPoolTag = 'TDSP';
    return WdfDriverCreate(driverObject, registryPath, WDF_NO_OBJECT_ATTRIBUTES, &config, WDF_NO_HANDLE);
}
