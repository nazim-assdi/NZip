#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shobjidl.h>
#include <propsys.h>
#include <objidl.h>
#include <ole2.h>
#include <string>
#include <vector>
#include <atomic>
#include <cwctype>
#include <new>

namespace {
constexpr wchar_t kPreviewClsidText[] = L"{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}";
const CLSID CLSID_NZipPreview =
{ 0xc4f7e22b, 0x6a90, 0x4b2c, { 0x8f, 0x0c, 0x3e, 0x6d, 0x9a, 0x4b, 0x21, 0x01 } };

HMODULE g_module = nullptr;
std::atomic<long> g_object_count{ 0 };
std::atomic<long> g_server_locks{ 0 };

std::wstring ModuleDirectory() {
    wchar_t path[MAX_PATH]{};
    const DWORD length = GetModuleFileNameW(g_module, path, MAX_PATH);
    if (length == 0 || length >= MAX_PATH) return {};
    std::wstring result(path, length);
    const auto slash = result.find_last_of(L"\\/");
    if (slash == std::wstring::npos) return {};
    result.resize(slash);
    return result;
}

std::string ToUtf8(const std::wstring& value) {
    if (value.empty()) return {};
    const int bytes = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS,
        value.data(), static_cast<int>(value.size()), nullptr, 0, nullptr, nullptr);
    if (bytes <= 0) return {};
    std::string result(static_cast<size_t>(bytes), '\0');
    WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS,
        value.data(), static_cast<int>(value.size()), result.data(), bytes, nullptr, nullptr);
    return result;
}

std::wstring FromUtf8(const char* value) {
    if (value == nullptr || *value == '\0') return {};
    const int chars = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS,
        value, -1, nullptr, 0);
    if (chars <= 0) return {};
    std::wstring result(static_cast<size_t>(chars), L'\0');
    MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS,
        value, -1, result.data(), chars);
    if (!result.empty() && result.back() == L'\0') result.pop_back();
    return result;
}

std::wstring ExtensionFromName(const wchar_t* name) {
    if (name == nullptr) return {};
    std::wstring value(name);
    const auto slash = value.find_last_of(L"\\/");
    if (slash != std::wstring::npos) value = value.substr(slash + 1);
    const auto dot = value.find_last_of(L'.');
    if (dot == std::wstring::npos || dot == 0) return {};
    std::wstring extension = value.substr(dot);
    if (extension.size() > 16) return {};
    for (auto& ch : extension) ch = static_cast<wchar_t>(towlower(ch));
    return extension;
}

std::wstring MakeTemporaryPath(const std::wstring& extension) {
    wchar_t temp_dir[MAX_PATH]{};
    const DWORD length = GetTempPathW(MAX_PATH, temp_dir);
    if (length == 0 || length >= MAX_PATH) return {};

    GUID guid{};
    if (FAILED(CoCreateGuid(&guid))) return {};
    wchar_t id[64]{};
    if (StringFromGUID2(guid, id, 64) == 0) return {};
    std::wstring file = temp_dir;
    file += L"NZipPreview_";
    file += id;
    file += extension.empty() ? L".archive" : extension;
    return file;
}

HRESULT CopyStreamToTemp(IStream* stream, const std::wstring& extension, std::wstring& path) {
    if (stream == nullptr) return E_POINTER;
    LARGE_INTEGER zero{};
    HRESULT hr = stream->Seek(zero, STREAM_SEEK_SET, nullptr);
    if (FAILED(hr)) return hr;

    path = MakeTemporaryPath(extension);
    if (path.empty()) return HRESULT_FROM_WIN32(ERROR_CANNOT_MAKE);

    HANDLE output = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW,
        FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
    if (output == INVALID_HANDLE_VALUE) {
        path.clear();
        return HRESULT_FROM_WIN32(GetLastError());
    }

    HRESULT result = S_OK;
    BYTE buffer[64 * 1024];
    while (true) {
        ULONG read = 0;
        hr = stream->Read(buffer, sizeof(buffer), &read);
        if (FAILED(hr)) { result = hr; break; }
        if (read == 0) break;

        DWORD written = 0;
        if (!WriteFile(output, buffer, read, &written, nullptr) || written != read) {
            result = HRESULT_FROM_WIN32(GetLastError());
            break;
        }
    }
    if (!FlushFileBuffers(output) && SUCCEEDED(result))
        result = HRESULT_FROM_WIN32(GetLastError());
    CloseHandle(output);

    if (FAILED(result)) {
        DeleteFileW(path.c_str());
        path.clear();
    }
    return result;
}

HRESULT GetPreviewText(const std::wstring& archive_path, std::wstring& text) {
    const std::wstring directory = ModuleDirectory();
    if (directory.empty()) return HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND);

    const std::wstring engine_path = directory + L"\\nzip_engine.dll";
    HMODULE engine = LoadLibraryExW(engine_path.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (engine == nullptr) return HRESULT_FROM_WIN32(GetLastError());

    using PreviewFn = int (__cdecl*)(const char*, char*, size_t);
    using ErrorFn = const char* (__cdecl*)();
    auto preview = reinterpret_cast<PreviewFn>(GetProcAddress(engine, "nzip_preview_archive"));
    auto last_error = reinterpret_cast<ErrorFn>(GetProcAddress(engine, "nzip_last_error_message"));

    HRESULT result = E_FAIL;
    if (preview == nullptr || last_error == nullptr) {
        result = HRESULT_FROM_WIN32(ERROR_PROC_NOT_FOUND);
    } else {
        const std::string utf8_path = ToUtf8(archive_path);
        std::vector<char> buffer(1024 * 1024, '\0');
        const int code = preview(utf8_path.c_str(), buffer.data(), buffer.size());
        if (code == 0) {
            text = FromUtf8(buffer.data());
            result = S_OK;
        } else {
            const char* error = last_error();
            text = FromUtf8(error);
            if (text.empty()) text = L"NZip could not preview this archive.";
            result = HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
        }
    }
    FreeLibrary(engine);
    return result;
}

class PreviewHandler final :
    public IPreviewHandler,
    public IOleWindow,
    public IObjectWithSite,
    public IInitializeWithStream,
    public IInitializeWithFile {
public:
    PreviewHandler() { ++g_object_count; }
    ~PreviewHandler() override {
        Unload();
        --g_object_count;
    }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override {
        if (object == nullptr) return E_POINTER;
        *object = nullptr;

        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IPreviewHandler)) {
            *object = static_cast<IPreviewHandler*>(this);
        } else if (IsEqualIID(riid, IID_IOleWindow)) {
            *object = static_cast<IOleWindow*>(this);
        } else if (IsEqualIID(riid, IID_IObjectWithSite)) {
            *object = static_cast<IObjectWithSite*>(this);
        } else if (IsEqualIID(riid, IID_IInitializeWithStream)) {
            *object = static_cast<IInitializeWithStream*>(this);
        } else if (IsEqualIID(riid, IID_IInitializeWithFile)) {
            *object = static_cast<IInitializeWithFile*>(this);
        } else {
            return E_NOINTERFACE;
        }

        AddRef();
        return S_OK;
    }

    ULONG STDMETHODCALLTYPE AddRef() override {
        return static_cast<ULONG>(++references_);
    }

    ULONG STDMETHODCALLTYPE Release() override {
        const ULONG remaining = static_cast<ULONG>(--references_);
        if (remaining == 0) delete this;
        return remaining;
    }

    HRESULT STDMETHODCALLTYPE Initialize(IStream* stream, DWORD) override {
        if (stream == nullptr) return E_POINTER;
        if (stream_ != nullptr) return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
        stream->AddRef();
        stream_ = stream;

        STATSTG stat{};
        if (SUCCEEDED(stream_->Stat(&stat, STATFLAG_DEFAULT)) && stat.pwcsName != nullptr) {
            extension_ = ExtensionFromName(stat.pwcsName);
            CoTaskMemFree(stat.pwcsName);
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE Initialize(LPCWSTR file_path, DWORD) override {
        if (file_path == nullptr || *file_path == L'\0') return E_INVALIDARG;
        if (!file_path_.empty() || stream_ != nullptr)
            return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
        file_path_ = file_path;
        extension_ = ExtensionFromName(file_path);
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) override {
        if (site != nullptr) site->AddRef();
        if (site_ != nullptr) site_->Release();
        site_ = site;
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** site) override {
        if (site == nullptr) return E_POINTER;
        *site = nullptr;
        if (site_ == nullptr) return E_FAIL;
        return site_->QueryInterface(riid, site);
    }

    HRESULT STDMETHODCALLTYPE SetWindow(HWND parent, const RECT* rect) override {
        if (parent == nullptr || rect == nullptr) return E_INVALIDARG;
        parent_ = parent;
        rect_ = *rect;
        return CreatePreviewWindow();
    }

    HRESULT STDMETHODCALLTYPE SetRect(const RECT* rect) override {
        if (rect == nullptr) return E_POINTER;
        rect_ = *rect;
        if (window_ != nullptr) {
            MoveWindow(window_, rect_.left, rect_.top,
                rect_.right - rect_.left, rect_.bottom - rect_.top, TRUE);
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE DoPreview() override {
        if (parent_ == nullptr) return E_UNEXPECTED;
        HRESULT hr = CreatePreviewWindow();
        if (FAILED(hr)) return hr;

        std::wstring path = file_path_;
        if (path.empty()) {
            hr = CopyStreamToTemp(stream_, extension_, temp_path_);
            if (FAILED(hr)) return ShowError(L"Could not read the archive stream.");
            path = temp_path_;
        }

        std::wstring text;
        hr = GetPreviewText(path, text);
        if (FAILED(hr) && text.empty())
            text = L"NZip preview is unavailable for this file.";
        SetWindowTextW(window_, text.c_str());
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE Unload() override {
        if (window_ != nullptr) {
            DestroyWindow(window_);
            window_ = nullptr;
        }
        if (stream_ != nullptr) {
            stream_->Release();
            stream_ = nullptr;
        }
        if (!temp_path_.empty()) {
            DeleteFileW(temp_path_.c_str());
            temp_path_.clear();
        }
        file_path_.clear();
        extension_.clear();
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE SetFocus() override {
        if (window_ == nullptr) return E_UNEXPECTED;
        ::SetFocus(window_);
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE QueryFocus(HWND* window) override {
        if (window == nullptr) return E_POINTER;
        *window = ::GetFocus();
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE TranslateAccelerator(MSG* message) override {
        if (message == nullptr) return E_POINTER;
        return S_FALSE;
    }

    HRESULT STDMETHODCALLTYPE GetWindow(HWND* window) override {
        if (window == nullptr) return E_POINTER;
        *window = parent_;
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE ContextSensitiveHelp(BOOL) override {
        return E_NOTIMPL;
    }

private:
    HRESULT CreatePreviewWindow() {
        if (window_ != nullptr) return S_OK;
        if (parent_ == nullptr) return E_UNEXPECTED;

        window_ = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"Preparing NZip preview…",
            WS_CHILD | WS_VISIBLE | WS_TABSTOP | ES_MULTILINE | ES_READONLY |
            ES_AUTOVSCROLL | ES_AUTOHSCROLL | WS_VSCROLL | WS_HSCROLL,
            rect_.left, rect_.top, rect_.right - rect_.left, rect_.bottom - rect_.top,
            parent_, nullptr, g_module, nullptr);
        if (window_ == nullptr) return HRESULT_FROM_WIN32(GetLastError());

        SendMessageW(window_, EM_SETLIMITTEXT, 0, 0);
        SendMessageW(window_, WM_SETFONT,
            reinterpret_cast<WPARAM>(GetStockObject(DEFAULT_GUI_FONT)), TRUE);
        return S_OK;
    }

    HRESULT ShowError(const wchar_t* message) {
        if (window_ != nullptr) SetWindowTextW(window_, message);
        return S_OK;
    }

    std::atomic<ULONG> references_{ 1 };
    HWND parent_ = nullptr;
    HWND window_ = nullptr;
    RECT rect_{};
    IStream* stream_ = nullptr;
    IUnknown* site_ = nullptr;
    std::wstring file_path_;
    std::wstring extension_;
    std::wstring temp_path_;
};

class PreviewClassFactory final : public IClassFactory {
public:
    PreviewClassFactory() { ++g_object_count; }
    ~PreviewClassFactory() override { --g_object_count; }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override {
        if (object == nullptr) return E_POINTER;
        *object = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IClassFactory)) {
            *object = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }

    ULONG STDMETHODCALLTYPE AddRef() override {
        return static_cast<ULONG>(++references_);
    }

    ULONG STDMETHODCALLTYPE Release() override {
        const ULONG remaining = static_cast<ULONG>(--references_);
        if (remaining == 0) delete this;
        return remaining;
    }

    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** object) override {
        if (object == nullptr) return E_POINTER;
        *object = nullptr;
        if (outer != nullptr) return CLASS_E_NOAGGREGATION;

        auto* handler = new (std::nothrow) PreviewHandler();
        if (handler == nullptr) return E_OUTOFMEMORY;
        const HRESULT hr = handler->QueryInterface(riid, object);
        handler->Release();
        return hr;
    }

    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override {
        if (lock) ++g_server_locks;
        else --g_server_locks;
        return S_OK;
    }

private:
    std::atomic<ULONG> references_{ 1 };
};
} // namespace

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
    }
    return TRUE;
}

extern "C" __declspec(dllexport) HRESULT WINAPI DllGetClassObject(
    REFCLSID clsid, REFIID riid, void** object) {
    if (!IsEqualCLSID(clsid, CLSID_NZipPreview)) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) PreviewClassFactory();
    if (factory == nullptr) return E_OUTOFMEMORY;
    const HRESULT hr = factory->QueryInterface(riid, object);
    factory->Release();
    return hr;
}

extern "C" __declspec(dllexport) HRESULT WINAPI DllCanUnloadNow() {
    return g_object_count.load() == 0 && g_server_locks.load() == 0 ? S_OK : S_FALSE;
}
