#pragma once
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32) || defined(_WIN64)
  #ifdef SCARLETT_SCRIPT_EXPORTS
    #define SCARLETT_SCRIPT_API __declspec(dllexport)
  #else
    #define SCARLETT_SCRIPT_API __declspec(dllimport)
  #endif
#else
  #define SCARLETT_SCRIPT_API __attribute__((visibility("default")))
#endif

#define SCARLETT_SCRIPT_ABI_VERSION 1

enum ScarlettEngineKind
{
    SCARLETT_ENGINE_CFXLUA  = 1,
    SCARLETT_ENGINE_QUICKJS = 2
};

enum ScarlettLogLevel
{
    SCARLETT_LOG_INFO  = 0,
    SCARLETT_LOG_WARN  = 1,
    SCARLETT_LOG_ERROR = 2
};

enum ScarlettEventScope
{
    SCARLETT_EVENT_LOCAL      = 0,
    SCARLETT_EVENT_NET_CLIENT = 1,
    SCARLETT_EVENT_NET_SERVER = 2
};

typedef struct ScarlettVmLimits
{
    uint64_t max_memory_bytes;
    uint32_t max_tick_ms;
    uint32_t max_instructions_per_tick;
    int32_t  sandbox_strict;
} ScarlettVmLimits;

typedef struct ScarlettVmStats
{
    uint64_t memory_used_bytes;
    uint64_t peak_memory_bytes;
    uint32_t active_threads;
    uint64_t ticks_executed;
    uint32_t watchdog_trips;
    uint64_t total_cpu_us;
} ScarlettVmStats;

typedef void (*ScarlettOnLogFn)(void* user_data, int32_t level, const char* msg);
typedef void (*ScarlettOnEmitEventFn)(void* user_data, const char* event_name, int32_t scope, const char* target, const uint8_t* mp, uint32_t mp_len);
typedef int32_t (*ScarlettOnCallExportFn)(void* user_data, const char* resource_name, const char* fn_name, const uint8_t* args_mp, uint32_t args_len, uint8_t* out_mp, uint32_t* out_len);
typedef int32_t (*ScarlettOnStateBagGetFn)(void* user_data, const char* bag_name, const char* key, char* out_json, uint32_t out_cap);
typedef void (*ScarlettOnStateBagSetFn)(void* user_data, const char* bag_name, const char* key, const char* val_json, int32_t replicated);
typedef int32_t (*ScarlettOnKvpGetFn)(void* user_data, const char* key, char* out_val, uint32_t out_cap);
typedef void (*ScarlettOnKvpSetFn)(void* user_data, const char* key, const char* val);
typedef int32_t (*ScarlettOnAceCheckFn)(void* user_data, const char* principal, const char* ace_object);
typedef int32_t (*ScarlettOnInvokeNativeFn)(void* user_data, uint64_t hash, const uint8_t* args_mp, uint32_t args_len, uint8_t* out_mp, uint32_t* out_len);

typedef struct ScarlettHostCallbacks
{
    ScarlettOnLogFn          on_log;
    ScarlettOnEmitEventFn    on_emit_event;
    ScarlettOnCallExportFn   on_call_export;
    ScarlettOnStateBagGetFn  on_statebag_get;
    ScarlettOnStateBagSetFn  on_statebag_set;
    ScarlettOnKvpGetFn       on_kvp_get;
    ScarlettOnKvpSetFn       on_kvp_set;
    ScarlettOnAceCheckFn     on_ace_check;
    ScarlettOnInvokeNativeFn on_invoke_native;
} ScarlettHostCallbacks;

SCARLETT_SCRIPT_API const char* scarlett_script_version(void);
SCARLETT_SCRIPT_API void* scarlett_vm_create(
    int32_t engine_kind,
    const char* resource_name,
    const ScarlettVmLimits* limits,
    const ScarlettHostCallbacks* cbs,
    void* user_data);
SCARLETT_SCRIPT_API void scarlett_vm_destroy(void* vm);
SCARLETT_SCRIPT_API int32_t scarlett_vm_eval(
    void* vm,
    const char* chunk_name,
    const char* code,
    uint32_t code_len,
    char* err_buf,
    uint32_t err_cap);
SCARLETT_SCRIPT_API int32_t scarlett_vm_tick(
    void* vm,
    uint64_t now_ms,
    char* err_buf,
    uint32_t err_cap);
SCARLETT_SCRIPT_API int32_t scarlett_vm_dispatch_event(
    void* vm,
    const char* event_name,
    const char* source_id,
    const uint8_t* mp,
    uint32_t mp_len,
    char* err_buf,
    uint32_t err_cap);
SCARLETT_SCRIPT_API int32_t scarlett_vm_call_export(
    void* vm,
    const char* fn_name,
    const uint8_t* args_mp,
    uint32_t args_len,
    uint8_t* out_mp,
    uint32_t* out_len,
    char* err_buf,
    uint32_t err_cap);
SCARLETT_SCRIPT_API int32_t scarlett_vm_get_stats(void* vm, ScarlettVmStats* out_stats);

/* ---- Version 2 ----------------------------------------------------------------------------------------
   One machine per resource and one generic call to the host, with its arguments in MessagePack.
   Adding a host function does not change this interface. Version 1 stays as it was. */
#define SCARLETT_RESOURCE_ABI_VERSION 2

/* What a machine asks of its host. The first ones need a machine to understand them; the rest of the
   functions that a script sees are found by name (FIND) and called by number (INVOKE). */
enum ScarlettHostCall
{
    SCARLETT_HOST_LOG         = 1,  /* level, text */
    SCARLETT_HOST_EMIT        = 2,  /* name, packed arguments -> false when somebody cancelled it */
    SCARLETT_HOST_EMIT_NET    = 3,  /* name, target, packed arguments */
    SCARLETT_HOST_LISTEN      = 4,  /* name, on */
    SCARLETT_HOST_CALL_EXPORT = 5,  /* resource, name, packed arguments -> state, packed results | ticket */
    SCARLETT_HOST_CALL_REF    = 6,  /* instance, function, packed arguments -> same as CALL_EXPORT */
    SCARLETT_HOST_RESOLVE     = 7,  /* ticket, ok, packed results | error */
    SCARLETT_HOST_HOLD        = 8,  /* instance, function, +1 | -1 */
    SCARLETT_HOST_FIND        = 9,  /* name -> number | nil */
    SCARLETT_HOST_INVOKE      = 10, /* number, arguments... -> results... */
    SCARLETT_HOST_BAG_GET     = 11, /* bag, key -> value */
    SCARLETT_HOST_BAG_SET     = 12, /* bag, key, value, replicated */
    SCARLETT_HOST_BAG_WATCH   = 13, /* on */
    SCARLETT_HOST_COMMAND     = 14  /* name, restricted */
};

/* What the host asks of a machine. */
enum ScarlettResourceEntry
{
    SCARLETT_ENTRY_EVENT   = 1, /* name, source, from the network, packed arguments -> handlers run, -1 when not open to the network */
    SCARLETT_ENTRY_EXPORT  = 2, /* name, packed arguments, ticket -> state, packed results */
    SCARLETT_ENTRY_REF     = 3, /* function, packed arguments, ticket -> state, packed results */
    SCARLETT_ENTRY_RESOLVE = 4, /* ticket, ok, packed results | error */
    SCARLETT_ENTRY_COMMAND = 5, /* name, source, arguments, whole line */
    SCARLETT_ENTRY_BAG     = 6, /* bag, key, value, replicated */
    SCARLETT_ENTRY_PAGE    = 7, /* only on a client: name, whole path, method, headers, body, ticket -> true when somebody takes care of it */
    SCARLETT_ENTRY_KEY     = 8  /* only on a client: number of the key that was registered, down */
};

/* State of a call between resources. */
enum ScarlettCallState
{
    SCARLETT_CALL_MISSING = 0,
    SCARLETT_CALL_DONE    = 1,
    SCARLETT_CALL_WAITING = 2, /* the function is waiting for something; RESOLVE brings the result */
    SCARLETT_CALL_FAILED  = 3
};

/* Gives a result back. It can only be called while the call that received it is running. */
typedef void (*ScarlettReplyFn)(void* reply_ctx, const uint8_t* mp, uint32_t len);
/* 0 = fine, and the reply is an array of results. Anything else = error, and the reply is an array with its text. */
typedef int32_t (*ScarlettHostFn)(void* user_data, uint32_t fn, const uint8_t* args_mp, uint32_t args_len, ScarlettReplyFn reply, void* reply_ctx);

typedef struct ScarlettResourceSetup
{
    uint32_t struct_size;
    uint32_t is_server;
    uint64_t max_memory_bytes;
    uint32_t slice_ms;    /* a stretch of script that lasts longer is cut */
    uint32_t load_ms;     /* the same while a file is loaded */
    uint32_t max_threads;
    uint32_t instance;    /* number of this machine; never repeated while the host lives */
    ScarlettHostFn host;
    void* user_data;
} ScarlettResourceSetup;

typedef struct ScarlettResourceStats
{
    uint64_t memory_bytes;
    uint64_t peak_memory_bytes;
    uint64_t cpu_us;
    uint64_t ticks;
    uint32_t threads;
    uint32_t cuts;       /* stretches that lasted too long */
    uint32_t functions;  /* functions that other resources may still call */
    uint32_t errors;
} ScarlettResourceStats;

SCARLETT_SCRIPT_API uint32_t scarlett_resource_abi(void);
SCARLETT_SCRIPT_API void* scarlett_resource_create(const char* name, const ScarlettResourceSetup* setup, char* err_buf, uint32_t err_cap);
SCARLETT_SCRIPT_API void scarlett_resource_destroy(void* vm);
SCARLETT_SCRIPT_API int32_t scarlett_resource_load(void* vm, const char* file, const char* code, uint32_t code_len, uint64_t now_ms, char* err_buf, uint32_t err_cap);
/* Runs what is due. budget_us: after it, the rest waits for the next turn. next_ms: when it wants to be called again. */
SCARLETT_SCRIPT_API int32_t scarlett_resource_tick(void* vm, uint64_t now_ms, uint32_t budget_us, uint64_t* next_ms);
SCARLETT_SCRIPT_API int32_t scarlett_resource_enter(void* vm, uint32_t entry, const uint8_t* args_mp, uint32_t args_len, uint64_t now_ms,
    ScarlettReplyFn reply, void* reply_ctx, char* err_buf, uint32_t err_cap);
SCARLETT_SCRIPT_API void scarlett_resource_hold(void* vm, uint32_t function, int32_t delta);
SCARLETT_SCRIPT_API int32_t scarlett_resource_stats(void* vm, ScarlettResourceStats* out);

#ifdef __cplusplus
}
#endif
