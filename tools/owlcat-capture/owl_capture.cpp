// owl_capture: thin CLI wrapper around Owlcat Mono Profiler's client library.
// Either launches a target with the profiler DLL injected, or attaches to a target
// already hosting the profiler runtime (--attach, via tools/owlcat-bridge). Records
// managed allocations for a fixed duration and writes a self-contained .owl capture.
// Usage: owl_capture.exe --exe <target.exe> --dll <mono_profiler_mono.dll> --out <capture.owl>
//                        [--args "<target arguments>"] [--seconds <n>] [--port <n>]
//        owl_capture.exe --attach --out <capture.owl> [--seconds <n>] [--port <n>]
#include "mono_profiler_client.h"

#include <chrono>
#include <cstdlib>
#include <filesystem>
#include <iostream>
#include <string>
#include <system_error>
#include <thread>

namespace fs = std::filesystem;
using namespace std::chrono_literals;
using mono_profiler_client = owlcat::mono_profiler_client;

static void print_usage()
{
    std::cout <<
        "owl_capture - record a managed-memory capture from a launched process\n\n"
        "Usage: owl_capture --exe <target.exe> --dll <mono_profiler_mono.dll> --out <capture.owl>\n"
        "                   [--args \"<target arguments>\"] [--seconds <n>] [--port <n>]\n"
        "       owl_capture --attach --out <capture.owl> [--seconds <n>] [--port <n>]\n\n"
        "  --exe      Target executable to launch (for this repo: Orb Of Creation.exe).\n"
        "  --dll      Mono profiler server DLL to inject (mono_profiler_mono.dll).\n"
        "  --out      Output .owl capture path. Existing file is overwritten.\n"
        "  --args     Arguments passed to the target (default: none).\n"
        "  --attach   Connect to 127.0.0.1 instead of launching/injecting; use with the\n"
        "             BepInEx bridge plugin, which waits for this client before booting.\n"
        "  --seconds  Capture duration after connecting, in seconds (default: 20).\n"
        "  --port     Loopback TCP port for the profiler server (default: 8888).\n\n"
        "The target is left running when the capture finishes.\n";
}

static const char* launch_result_name(mono_profiler_client::LaunchResult result)
{
    switch (result)
    {
    case mono_profiler_client::OK: return "OK";
    case mono_profiler_client::DETOUR_CREATE_WITH_DLL_FAILED: return "DETOUR_CREATE_WITH_DLL_FAILED (profiler DLL missing or target protected)";
    case mono_profiler_client::DETOUR_PIPE_TIMEOUT: return "DETOUR_PIPE_TIMEOUT (target did not start the profiler pipe in time)";
    case mono_profiler_client::DETOUR_PIPE_FAILED: return "DETOUR_PIPE_FAILED";
    case mono_profiler_client::DETOUR_PIPE_READ_FAILED: return "DETOUR_PIPE_READ_FAILED";
    case mono_profiler_client::PDB_NOT_FOUND: return "PDB_NOT_FOUND (matching UnityPlayer PDB is missing next to the target)";
    case mono_profiler_client::DETOUR_FAILED: return "DETOUR_FAILED (UnityPlayer symbols did not match expected layout)";
    case mono_profiler_client::BAD_VERSION: return "BAD_VERSION (unsupported Unity version)";
    case mono_profiler_client::DETOUR_FAILED_LATE: return "DETOUR_FAILED_LATE (player_init_engine_graphics detour failed)";
    case mono_profiler_client::CONNECT_FAILED: return "CONNECT_FAILED (profiler server started but client could not connect)";
    }
    return "UNKNOWN";
}

int main(int argc, char** argv)
{
    std::string exe, dll, out, args;
    int seconds = 20;
    int port = 8888;
    bool attach = false;

    for (int i = 1; i < argc; ++i)
    {
        const std::string arg = argv[i];
        auto value = [&]() -> std::string
        {
            if (i + 1 >= argc)
            {
                std::cerr << "Missing value for " << arg << "\n";
                std::exit(2);
            }
            return argv[++i];
        };
        if (arg == "--help" || arg == "-h")
        {
            print_usage();
            return 0;
        }
        else if (arg == "--exe") exe = value();
        else if (arg == "--dll") dll = value();
        else if (arg == "--out") out = value();
        else if (arg == "--args") args = value();
        else if (arg == "--seconds") seconds = std::atoi(value().c_str());
        else if (arg == "--port") port = std::atoi(value().c_str());
        else if (arg == "--attach") attach = true;
        else
        {
            std::cerr << "Unknown argument: " << arg << "\n";
            return 2;
        }
    }

    if (out.empty() || (!attach && (exe.empty() || dll.empty())))
    {
        print_usage();
        return 2;
    }
    if (seconds < 1 || seconds > 3600)
    {
        std::cerr << "--seconds must be between 1 and 3600\n";
        return 2;
    }
    if (port < 1 || port > 65535)
    {
        std::cerr << "--port must be between 1 and 65535\n";
        return 2;
    }

    std::error_code ec;
    fs::path exe_path;
    fs::path dll_path;
    if (!attach)
    {
        exe_path = fs::weakly_canonical(fs::absolute(exe), ec);
        if (ec || !fs::exists(exe_path))
        {
            std::cerr << "Target executable not found: " << exe << "\n";
            return 2;
        }
        dll_path = fs::weakly_canonical(fs::absolute(dll), ec);
        if (ec || !fs::exists(dll_path))
        {
            std::cerr << "Profiler DLL not found: " << dll << "\n";
            return 2;
        }
    }
    const fs::path out_path = fs::weakly_canonical(fs::absolute(out), ec);
    if (out_path.empty() || out_path.filename().empty() || out_path.filename() == ".")
    {
        std::cerr << "Invalid --out path: " << out << "\n";
        return 2;
    }
    fs::create_directories(out_path.parent_path(), ec);
    if (ec)
    {
        std::cerr << "Cannot create output directory: " << ec.message() << "\n";
        return 2;
    }

    // Work on a scratch database beside the output so the final .owl can be packed
    // while the live DB is still open. The container is written by save_db.
    const fs::path work_path = out_path.string() + ".working.sqlite";
    fs::remove(work_path, ec);
    fs::remove(work_path.string() + ".events", ec);
    fs::remove(out_path, ec);

    std::cout << (attach ? "[owl_capture] attaching to 127.0.0.1:" : "[owl_capture] launching: ") << (attach ? std::to_string(port) : exe_path.string()) << "\n";
    if (!attach)
    {
        std::cout << "[owl_capture] target args: " << args << "\n";
        std::cout << "[owl_capture] profiler DLL: " << dll_path.string() << "\n";
    }
    std::cout << "[owl_capture] output: " << out_path.string() << "\n";
    std::cout << "[owl_capture] capture length: " << seconds << "s on loopback port " << port << "\n";
    std::cout.flush();

    mono_profiler_client client;
    if (attach)
    {
        if (!client.start("127.0.0.1", port, work_path.string(), owlcat::CAPTURE_MANAGED, std::string()))
        {
            std::cerr << "[owl_capture] attach failed: could not connect to " << port << " (is the game running with the Owlcat bridge and -owlcat-memory?)\n";
            fs::remove(work_path, ec);
            fs::remove(work_path.string() + ".events", ec);
            return 3;
        }
    }
    else
    {
        const auto launch = client.launch_executable(exe_path.string(), args, port, work_path.string(), dll_path.string(),
                                                      owlcat::CAPTURE_MANAGED, std::string());
        if (launch != mono_profiler_client::OK)
        {
            std::cerr << "[owl_capture] launch failed: " << launch_result_name(launch) << " (code " << static_cast<int>(launch) << ")\n";
            fs::remove(work_path, ec);
            fs::remove(work_path.string() + ".events", ec);
            return 3;
        }
    }

    std::cout << "[owl_capture] connected; recording managed allocations...\n";
    std::cout.flush();
    bool disconnected = false;
    for (int elapsed = 0; elapsed < seconds; ++elapsed)
    {
        std::this_thread::sleep_for(1s);
        if (!client.is_connected() && !client.is_connecting())
        {
            disconnected = true;
            std::cerr << "[owl_capture] connection lost at " << (elapsed + 1) << "s\n";
            break;
        }
        if (elapsed == 0 || (elapsed + 1) % 5 == 0 || elapsed + 1 == seconds)
        {
            std::cout << "[owl_capture] t=" << (elapsed + 1) << "s events=" << client.get_db_inserted_events_count() << "\n";
            std::cout.flush();
        }
    }

    std::cout << "[owl_capture] stopping capture and packing .owl...\n";
    std::cout.flush();
    client.stop();
    const bool saved = client.save_db(out_path.string(), true);
    client.close_db();

    if (!saved || !fs::exists(out_path) || fs::file_size(out_path, ec) == 0)
    {
        std::cerr << "[owl_capture] FAILED to save capture: " << out_path.string() << "\n";
        return 4;
    }
    if (disconnected)
    {
        std::cerr << "[owl_capture] saved a partial capture after disconnect: " << out_path.string() << "\n";
        return 5;
    }

    // These working files are no longer needed once the container is packed.
    fs::remove(work_path, ec);
    fs::remove(work_path.string() + ".events", ec);
    fs::remove(work_path.string() + "-journal", ec);
    fs::remove(out_path.string() + ".dbtmp", ec);

    std::cout << "[owl_capture] saved: " << out_path.string() << " (" << fs::file_size(out_path, ec) << " bytes)\n";
    std::cout << "[owl_capture] the game is still running; close it normally when finished.\n";
    return 0;
}
