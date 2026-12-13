#include "ui.h"

#include "log.h"
#include "setup.h"
#include "util.h"
#include "version.h"

#include <cstdio>

namespace mp {
namespace {

const wchar_t* kWindowClass = L"MirrorpondHUDSetupWindow";
const int kIdPrimary = 1001;
const int kIdCancel = 1002;
const UINT kMsgProgress = WM_APP + 11;
const UINT kMsgDone = WM_APP + 12;

enum UiMode
{
    kModeIdle,
    kModeWorking,
    kModeDone,
    kModeFailed
};

struct UiState
{
    HWND hwnd = nullptr;
    HWND primary = nullptr;
    HWND cancel = nullptr;
    HFONT titleFont = nullptr;
    HFONT bodyFont = nullptr;
    HFONT smallFont = nullptr;
    int dpi = 96;
    UiMode mode = kModeIdle;
    int percent = 0;
    std::wstring status;
    std::wstring detail;
    bool uninstall = false;
};

UiState g_ui;
HANDLE g_worker = nullptr;

int Scale(int value)
{
    return MulDiv(value, g_ui.dpi, 96);
}

void SetStatus(const std::wstring& text)
{
    g_ui.status = text;
    if (g_ui.hwnd != nullptr) InvalidateRect(g_ui.hwnd, nullptr, TRUE);
}

void ApplyMode()
{
    switch (g_ui.mode)
    {
    case kModeIdle:
        SetWindowTextW(g_ui.primary, g_ui.uninstall ? L"卸载" : L"安装");
        SetWindowTextW(g_ui.cancel, L"取消");
        EnableWindow(g_ui.primary, TRUE);
        EnableWindow(g_ui.cancel, TRUE);
        break;
    case kModeWorking:
        EnableWindow(g_ui.primary, FALSE);
        EnableWindow(g_ui.cancel, TRUE);
        SetWindowTextW(g_ui.cancel, L"取消");
        break;
    case kModeDone:
    case kModeFailed:
        SetWindowTextW(g_ui.primary, L"关闭");
        SetWindowTextW(g_ui.cancel, L"");
        EnableWindow(g_ui.primary, TRUE);
        EnableWindow(g_ui.cancel, FALSE);
        SetFocus(g_ui.primary);
        break;
    }
    InvalidateRect(g_ui.hwnd, nullptr, TRUE);
}

void ProgressSinkToUi(int percent)
{
    if (g_ui.hwnd != nullptr && IsWindow(g_ui.hwnd))
    {
        PostMessageW(g_ui.hwnd, kMsgProgress, static_cast<WPARAM>(percent), 0);
    }
}

DWORD WINAPI WorkerProc(LPVOID)
{
    InstallResult* result = new InstallResult();
    if (g_opt.uninstall)
    {
        int code = LaunchUninstallerCopy();
        result->code = code;
        result->message = code == kExitOk ? L"卸载完成，用户数据已保留。"
                                          : L"卸载失败（退出码 " + std::to_wstring(code) +
                                                L"），详见 install.log。";
    }
    else
    {
        *result = RunInstallFlow();
    }
    if (g_ui.hwnd != nullptr && IsWindow(g_ui.hwnd))
    {
        PostMessageW(g_ui.hwnd, kMsgDone, 0, reinterpret_cast<LPARAM>(result));
    }
    else
    {
        delete result;
    }
    return 0;
}

void StartWork()
{
    if (g_ui.mode == kModeWorking) return;
    g_ui.mode = kModeWorking;
    g_ui.percent = 0;
    g_ui.detail.clear();
    SetStatus(g_opt.uninstall ? L"正在卸载…" : L"正在安装，请不要关闭窗口…");
    ApplyMode();
    SetProgressSink(ProgressSinkToUi);
    g_worker = CreateThread(nullptr, 0, WorkerProc, nullptr, 0, nullptr);
}

void LayoutChildren(HWND hwnd)
{
    RECT rc{};
    GetClientRect(hwnd, &rc);
    int margin = Scale(28);
    int buttonW = Scale(112);
    int buttonH = Scale(38);
    int gap = Scale(12);
    int bottom = rc.bottom - margin;
    MoveWindow(g_ui.primary, rc.right - margin - buttonW, bottom - buttonH, buttonW, buttonH, TRUE);
    MoveWindow(g_ui.cancel, rc.right - margin - buttonW * 2 - gap, bottom - buttonH, buttonW,
               buttonH, TRUE);
}

void PaintContent(HWND hwnd, HDC dc)
{
    RECT rc{};
    GetClientRect(hwnd, &rc);
    HBRUSH white = CreateSolidBrush(RGB(255, 255, 255));
    FillRect(dc, &rc, white);
    DeleteObject(white);

    int margin = Scale(30);
    int top = Scale(28);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, RGB(0, 0, 0));

    // 标题
    HGDIOBJ old = SelectObject(dc, g_ui.titleFont);
    RECT titleRect{margin, top, rc.right - margin, top + Scale(34)};
    std::wstring title = g_opt.uninstall ? L"卸载 MirrorpondHUD 镜潭一览"
                                         : L"安装 MirrorpondHUD 镜潭一览";
    DrawTextW(dc, title.c_str(), -1, &titleRect, DT_LEFT | DT_SINGLELINE | DT_NOPREFIX);

    // 副标题（版本 + 形态）
    SelectObject(dc, g_ui.smallFont);
    SetTextColor(dc, RGB(110, 110, 110));
    RECT subRect{margin, top + Scale(36), rc.right - margin, top + Scale(56)};
    std::wstring sub = L"版本 " + std::wstring(MIRRORPOND_VERSION) + L" · 每用户安装 · 无需管理员权限";
    DrawTextW(dc, sub.c_str(), -1, &subRect, DT_LEFT | DT_SINGLELINE | DT_NOPREFIX);

    // 状态文案（自动换行，失败原因可能较长）
    SelectObject(dc, g_ui.bodyFont);
    SetTextColor(dc, RGB(0, 0, 0));
    RECT statusRect{margin, top + Scale(80), rc.right - margin, top + Scale(170)};
    DrawTextW(dc, g_ui.status.c_str(), -1, &statusRect,
              DT_LEFT | DT_TOP | DT_WORDBREAK | DT_NOPREFIX);

    // 进度条：黑色实心条 + 浅灰底槽，只在工作/完成阶段可见
    if (g_ui.mode == kModeWorking || g_ui.mode == kModeDone)
    {
        int barTop = top + Scale(180);
        int barHeight = Scale(8);
        RECT track{margin, barTop, rc.right - margin, barTop + barHeight};
        HBRUSH trackBrush = CreateSolidBrush(RGB(232, 232, 232));
        FillRect(dc, &track, trackBrush);
        DeleteObject(trackBrush);
        int filled = MulDiv(track.right - track.left, g_ui.percent, 100);
        if (filled > 0)
        {
            RECT fill{margin, barTop, margin + filled, barTop + barHeight};
            HBRUSH fillBrush = CreateSolidBrush(RGB(0, 0, 0));
            FillRect(dc, &fill, fillBrush);
            DeleteObject(fillBrush);
        }
    }

    // 失败细节 / 日志位置：给排查留入口，不写实现细节。
    SelectObject(dc, g_ui.smallFont);
    SetTextColor(dc, RGB(110, 110, 110));
    RECT footRect{margin, rc.bottom - Scale(70), rc.right - margin, rc.bottom - Scale(20)};
    std::wstring foot = g_ui.detail;
    if (foot.empty() && g_log.opened())
    {
        foot = L"日志：" + g_log.path();
    }
    DrawTextW(dc, foot.c_str(), -1, &footRect,
              DT_LEFT | DT_BOTTOM | DT_WORDBREAK | DT_NOPREFIX);

    SelectObject(dc, old);
}

void DrawOwnerButton(const DRAWITEMSTRUCT* dis)
{
    if (dis == nullptr) return;
    bool primary = dis->CtlID == kIdPrimary;
    bool disabled = (dis->itemState & ODS_DISABLED) != 0;
    bool empty = false;
    wchar_t text[128] = {0};
    GetWindowTextW(dis->hwndItem, text, static_cast<int>(std::size(text)));
    if (text[0] == L'\0') empty = true;

    COLORREF bg = RGB(0, 0, 0);
    COLORREF fg = RGB(255, 255, 255);
    if (!primary)
    {
        bg = RGB(255, 255, 255);
        fg = RGB(0, 0, 0);
    }
    if (disabled)
    {
        bg = primary ? RGB(120, 120, 120) : RGB(255, 255, 255);
        fg = primary ? RGB(235, 235, 235) : RGB(185, 185, 185);
    }

    HBRUSH brush = CreateSolidBrush(bg);
    FillRect(dis->hDC, &dis->rcItem, brush);
    DeleteObject(brush);
    if (!primary)
    {
        HBRUSH frame = static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));
        FrameRect(dis->hDC, &dis->rcItem, frame);
    }

    SetBkMode(dis->hDC, TRANSPARENT);
    SetTextColor(dis->hDC, fg);
    HGDIOBJ old = SelectObject(dis->hDC, g_ui.bodyFont);
    RECT textRect = dis->rcItem;
    DrawTextW(dis->hDC, empty ? L"" : text, -1, &textRect,
              DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
    SelectObject(dis->hDC, old);
}

LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam)
{
    switch (msg)
    {
    case WM_CREATE:
    {
        g_ui.hwnd = hwnd;
        HDC dc = GetDC(hwnd);
        g_ui.dpi = GetDeviceCaps(dc, LOGPIXELSX);
        ReleaseDC(hwnd, dc);

        g_ui.titleFont = CreateFontW(-Scale(23), 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE,
                                     DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                                     CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Microsoft YaHei UI");
        g_ui.bodyFont = CreateFontW(-Scale(16), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                                    DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                                    CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Microsoft YaHei UI");
        g_ui.smallFont = CreateFontW(-Scale(12), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                                     DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                                     CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Microsoft YaHei UI");

        g_ui.primary = CreateWindowExW(0, L"BUTTON", L"安装",
                                       WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_OWNERDRAW,
                                       0, 0, 10, 10, hwnd, reinterpret_cast<HMENU>(static_cast<INT_PTR>(kIdPrimary)),
                                       nullptr, nullptr);
        g_ui.cancel = CreateWindowExW(0, L"BUTTON", L"取消",
                                      WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_OWNERDRAW, 0, 0, 10,
                                      10, hwnd, reinterpret_cast<HMENU>(static_cast<INT_PTR>(kIdCancel)), nullptr,
                                      nullptr);
        ApplyMode();
        LayoutChildren(hwnd);
        SetFocus(g_ui.primary);
        return 0;
    }
    case WM_SIZE:
        LayoutChildren(hwnd);
        return 0;
    case WM_PAINT:
    {
        PAINTSTRUCT ps{};
        HDC dc = BeginPaint(hwnd, &ps);
        PaintContent(hwnd, dc);
        EndPaint(hwnd, &ps);
        return 0;
    }
    case WM_DRAWITEM:
        DrawOwnerButton(reinterpret_cast<const DRAWITEMSTRUCT*>(lParam));
        return TRUE;
    case WM_APP + 11: // 进度
        g_ui.percent = static_cast<int>(wParam);
        InvalidateRect(hwnd, nullptr, FALSE);
        return 0;
    case WM_APP + 12: // 完成
    {
        InstallResult* result = reinterpret_cast<InstallResult*>(lParam);
        if (result != nullptr)
        {
            g_ui.percent = 100;
            g_ui.mode = result->code == kExitOk ? kModeDone
                                                : (result->code == kExitCancelled ? kModeFailed
                                                                                  : kModeFailed);
            g_ui.status = result->message;
            g_ui.detail = result->code == kExitOk ? std::wstring() : result->message;
            if (g_log.opened()) g_ui.detail = L"日志：" + g_log.path();
            delete result;
        }
        SetProgressSink(nullptr);
        ApplyMode();
        return 0;
    }
    case WM_COMMAND:
    {
        int id = LOWORD(wParam);
        if (id == kIdPrimary)
        {
            if (g_ui.mode == kModeIdle) StartWork();
            else DestroyWindow(hwnd);
            return 0;
        }
        if (id == kIdCancel)
        {
            if (g_ui.mode == kModeWorking)
            {
                RequestCancel();
                SetStatus(L"正在取消，请稍候…");
            }
            else
            {
                DestroyWindow(hwnd);
            }
            return 0;
        }
        return 0;
    }
    case WM_CLOSE:
        if (g_ui.mode == kModeWorking)
        {
            RequestCancel();
            SetStatus(L"正在取消，请稍候…");
            return 0;
        }
        DestroyWindow(hwnd);
        return 0;
    case WM_DESTROY:
        SetProgressSink(nullptr);
        if (g_ui.titleFont != nullptr) DeleteObject(g_ui.titleFont);
        if (g_ui.bodyFont != nullptr) DeleteObject(g_ui.bodyFont);
        if (g_ui.smallFont != nullptr) DeleteObject(g_ui.smallFont);
        g_ui.titleFont = nullptr;
        g_ui.bodyFont = nullptr;
        g_ui.smallFont = nullptr;
        g_ui.hwnd = nullptr;
        PostQuitMessage(0);
        return 0;
    default:
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}

} // namespace

void EnsureConsoleAttached()
{
    if (GetConsoleWindow() != nullptr) return;
    // 安装器是 /SUBSYSTEM:WINDOWS：从 cmd/PowerShell 启动时附着父控制台，--help 与 --silent
    // 的输出才有地方去。失败不是错误（双击启动本来就没有控制台）。
    AttachConsole(ATTACH_PARENT_PROCESS);
}

void ConsoleWriteLine(const std::wstring& line)
{
    HANDLE out = GetStdHandle(STD_OUTPUT_HANDLE);
    if (out == nullptr || out == INVALID_HANDLE_VALUE) return;
    DWORD written = 0;
    std::wstring text = line + L"\r\n";
    if (!WriteConsoleW(out, text.c_str(), static_cast<DWORD>(text.size()), &written, nullptr))
    {
        // stdout 被重定向（管道/文件）时 WriteConsoleW 必然失败；转成 UTF-8 用 WriteFile，
        // 否则 --help 与 --silent 的结果在自动化测试里完全看不见。
        int need = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), static_cast<int>(text.size()),
                                       nullptr, 0, nullptr, nullptr);
        if (need <= 0) return;
        std::string utf8(static_cast<size_t>(need), '\0');
        WideCharToMultiByte(CP_UTF8, 0, text.c_str(), static_cast<int>(text.size()),
                            &utf8[0], need, nullptr, nullptr);
        WriteFile(out, utf8.data(), static_cast<DWORD>(utf8.size()), &written, nullptr);
    }
}

int RunUi()
{
    g_ui.uninstall = g_opt.uninstall;
    g_ui.mode = kModeIdle;
    g_ui.status = g_opt.uninstall
                      ? L"将删除程序文件与快捷方式，用户配置和日志会保留。"
                      : L"将安装到当前用户目录，并创建开始菜单快捷方式。";

    HINSTANCE instance = GetModuleHandleW(nullptr);
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hbrBackground = reinterpret_cast<HBRUSH>(GetStockObject(WHITE_BRUSH));
    wc.lpszClassName = kWindowClass;
    wc.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    wc.hIconSm = wc.hIcon;
    if (RegisterClassExW(&wc) == 0 && GetLastError() != ERROR_CLASS_ALREADY_EXISTS)
    {
        ConsoleWriteLine(L"注册窗口类失败");
        return kExitFail;
    }

    int width = Scale(620);
    int height = Scale(380);
    RECT work{};
    SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
    int x = work.left + ((work.right - work.left) - width) / 2;
    int y = work.top + ((work.bottom - work.top) - height) / 2;

    HWND hwnd = CreateWindowExW(WS_EX_APPWINDOW, kWindowClass, L"MirrorpondHUD 镜潭一览 安装程序",
                                WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX, x, y,
                                width, height, nullptr, nullptr, instance, nullptr);
    if (hwnd == nullptr)
    {
        ConsoleWriteLine(L"创建安装窗口失败");
        return kExitFail;
    }
    ShowWindow(hwnd, SW_SHOW);
    UpdateWindow(hwnd);

    if (g_opt.preview)
    {
        // --ui-preview：只展示窗口，不做任何改动，用于自查/截图。
        g_ui.mode = kModeIdle;
        SetStatus(L"（预览模式：不会安装任何文件）");
    }

    MSG msg{};
    while (GetMessageW(&msg, nullptr, 0, 0) > 0)
    {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    if (g_worker != nullptr)
    {
        // 窗口已关闭但工作线程仍在（用户在取消后立刻关窗）：等它收尾，避免进程退出时写一半。
        WaitForSingleObject(g_worker, 30 * 1000);
        CloseHandle(g_worker);
        g_worker = nullptr;
    }
    return g_ui.mode == kModeFailed ? kExitFail : kExitOk;
}

} // namespace mp
