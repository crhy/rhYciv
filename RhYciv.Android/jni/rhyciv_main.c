// The Android entry point: a native activity whose lib_name is "rhyciv".
//
// The system loads this library and calls ANativeActivity_onCreate (from
// native_app_glue, compiled into this library), which calls raylib's
// android_main, which calls main() below. main() boots the .NET runtime that
// ships in the same APK and runs RaylibUI.Program.Main on this thread, exactly
// as the desktop Program.Main does; raylib's InitWindow then picks up the
// activity's window through platform.app, which android_main has already set.
//
// The game data the desktop build reads beside its executable (FOSSart, Fonts,
// Shaders) is packed into the APK's assets, which an app cannot read as files.
// On first run the whole set is unpacked into the app's internal data directory
// and RHYCIV_DATA_DIR points the engine and AssetPaths at it, so saves and
// settings live there too.

#include <dlfcn.h>
#include <jni.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>
#include <android/asset_manager.h>
#include <android/native_activity.h>
#include <android_native_app_glue.h>

#include <android/log.h>

#define LOG_TAG "rhyciv"
#define LOGI(...) __android_log_print(ANDROID_LOG_INFO, LOG_TAG, __VA_ARGS__)
#define LOGE(...) __android_log_print(ANDROID_LOG_ERROR, LOG_TAG, __VA_ARGS__)

// raylib exports this: the android_app android_main was called with.
extern struct android_app *GetAndroidApp(void);

// The mono embedding API, exported by libmonosgen-2.0.so (linked into this
// library; the APK carries it in the same native library directory).
typedef void MonoDomain;
typedef void MonoAssembly;
typedef void MonoImage;
typedef void MonoClass;
typedef void MonoMethod;
typedef void MonoObject;
typedef void MonoString;

extern MonoDomain *mono_get_root_domain(void);
extern void mono_domain_set(MonoDomain *domain, int force);
extern MonoDomain *mono_jit_thread_attach(MonoDomain *domain);
extern MonoAssembly *mono_assembly_open(const char *filename, int *status);
extern MonoAssembly *mono_assembly_load_full(void *aname, const char *basedir, int *status, int refonly);
extern MonoImage *mono_assembly_get_image(MonoAssembly *assembly);
extern MonoClass *mono_class_from_name(MonoImage *image, const char *name_space, const char *name);
extern MonoMethod *mono_class_get_method_from_name(MonoClass *klass, const char *name, int param_count);
extern MonoObject *mono_object_new(MonoDomain *domain, MonoClass *klass);
extern MonoObject *mono_runtime_invoke(MonoMethod *method, MonoObject *obj, void **params, MonoObject **exc);
extern MonoObject *mono_object_to_string(MonoObject *obj, MonoObject **exc);
extern char *mono_string_to_utf8(MonoString *string_obj);

static void EnsureDirectory(const char *path)
{
    struct stat info;
    if (stat(path, &info) == 0)
    {
        return;
    }
    // mkdir -p: create every missing segment.
    char buffer[1024];
    snprintf(buffer, sizeof(buffer), "%s", path);
    for (char *p = buffer + 1; *p; p++)
    {
        if (*p == '/')
        {
            *p = '\0';
            mkdir(buffer, 0777);
            *p = '/';
        }
    }
    mkdir(buffer, 0777);
}

static void ExtractAsset(AAssetManager *manager, const char *assetPath, const char *destination)
{
    AAsset *asset = AAssetManager_open(manager, assetPath, AASSET_MODE_BUFFER);
    if (asset == NULL)
    {
        LOGE("asset not found: %s", assetPath);
        return;
    }

    const off_t length = AAsset_getLength(asset);
    FILE *file = fopen(destination, "wb");
    if (file == NULL)
    {
        LOGE("cannot write %s", destination);
        AAsset_close(asset);
        return;
    }

    const char *data = (const char *)AAsset_getBuffer(asset);
    off_t written = fwrite(data, 1, (size_t)length, file);
    fclose(file);
    AAsset_close(asset);
    if (written != length)
    {
        LOGE("short write for %s", destination);
    }
}

static void ExtractDirectory(AAssetManager *manager, const char *assetDir, const char *destinationRoot)
{
    AAssetDir *dir = AAssetManager_openDir(manager, assetDir);
    if (dir == NULL)
    {
        LOGE("asset directory not found: %s", assetDir);
        return;
    }

    const char *name;
    while ((name = AAssetDir_getNextFileName(dir)) != NULL)
    {
        char assetPath[1024];
        snprintf(assetPath, sizeof(assetPath), "%s/%s", assetDir, name);

        char destination[1024];
        snprintf(destination, sizeof(destination), "%s/%s", destinationRoot, assetPath);

        AAssetDir *subdir = AAssetManager_openDir(manager, assetPath);
        if (subdir != NULL)
        {
            EnsureDirectory(destination);
            ExtractDirectory(manager, assetPath, destinationRoot);
            AAssetDir_close(subdir);
        }
        else
        {
            ExtractAsset(manager, assetPath, destination);
        }
    }
    AAssetDir_close(dir);
}

// Unpacks the game data into the internal data directory once, then points the
// engine at it. RHYCIV_DATA_DIR is where Settings keeps its data folder and the
// first built-in search path, and where AssetPaths resolves bundled files.
static void PrepareDataDirectory(ANativeActivity *activity)
{
    char dataDir[512];
    snprintf(dataDir, sizeof(dataDir), "%s/rhyciv", activity->internalDataPath);
    EnsureDirectory(dataDir);

    char stamp[600];
    snprintf(stamp, sizeof(stamp), "%s/.assets-extracted-v1", dataDir);
    if (access(stamp, F_OK) == 0)
    {
        setenv("RHYCIV_DATA_DIR", dataDir, 1);
        return;
    }

    const char *folders[] = { "FOSSart", "Fonts", "Shaders" };
    for (int i = 0; i < 3; i++)
    {
        char destination[600];
        snprintf(destination, sizeof(destination), "%s/%s", dataDir, folders[i]);
        EnsureDirectory(destination);
        ExtractDirectory(activity->assetManager, folders[i], dataDir);
    }

    FILE *stampFile = fopen(stamp, "w");
    if (stampFile != NULL)
    {
        fclose(stampFile);
    }
    setenv("RHYCIV_DATA_DIR", dataDir, 1);
    LOGI("assets extracted to %s", dataDir);
}

// Unpacks the managed assemblies (bundled into the APK under assets/assemblies)
// into the data directory so mono_assembly_open can load RhYciv.Android.dll by
// path; mono resolves the rest of the dependency graph from the same directory.
// Flat extraction: AAssetManager_openDir returns a handle for file entries here,
// so the generic directory walker would make empty subdirectories instead of
// writing the .dll files.
static void ExtractAssemblies(ANativeActivity *activity, const char *dataDir)
{
    char asmDir[600];
    snprintf(asmDir, sizeof(asmDir), "%s/assemblies", dataDir);
    EnsureDirectory(asmDir);

    char stamp[700];
    snprintf(stamp, sizeof(stamp), "%s/.assemblies-extracted-v2", asmDir);
    if (access(stamp, F_OK) == 0)
    {
        return;
    }

    AAssetDir *dir = AAssetManager_openDir(activity->assetManager, "assemblies");
    if (dir == NULL)
    {
        LOGE("no assemblies asset directory");
        return;
    }

    const char *name;
    while ((name = AAssetDir_getNextFileName(dir)) != NULL)
    {
        char assetPath[600];
        snprintf(assetPath, sizeof(assetPath), "assemblies/%s", name);
        char destination[700];
        snprintf(destination, sizeof(destination), "%s/assemblies/%s", dataDir, name);
        ExtractAsset(activity->assetManager, assetPath, destination);
    }
    AAssetDir_close(dir);

    FILE *stampFile = fopen(stamp, "w");
    if (stampFile != NULL)
    {
        fclose(stampFile);
    }
    LOGI("assemblies extracted to %s", asmDir);
}

static const char *GetNativeLibraryDir(JNIEnv *env, jobject activity)
{
    jclass activityClass = (*env)->GetObjectClass(env, activity);
    jmethodID getApplicationInfo = (*env)->GetMethodID(env, activityClass, "getApplicationInfo",
                                                        "()Landroid/content/pm/ApplicationInfo;");
    jobject applicationInfo = (*env)->CallObjectMethod(env, activity, getApplicationInfo);
    jclass infoClass = (*env)->GetObjectClass(env, applicationInfo);
    jfieldID nativeLibraryDir = (*env)->GetFieldID(env, infoClass, "nativeLibraryDir", "Ljava/lang/String;");
    jstring dir = (jstring)(*env)->GetObjectField(env, applicationInfo, nativeLibraryDir);
    return (*env)->GetStringUTFChars(env, dir, NULL);
}

int main(int argc, char **argv)
{
    struct android_app *app = GetAndroidApp();
    ANativeActivity *activity = app->activity;
    JavaVM *vm = activity->vm;
    JNIEnv *env = NULL;

    if ((*vm)->GetEnv(vm, (void **)&env, JNI_VERSION_1_6) != JNI_OK)
    {
        (*vm)->AttachCurrentThread(vm, &env, NULL);
    }

    // app->activity is the native ANativeActivity struct; the Java Activity
    // object is its 'clazz' field, which is what JNI needs here.
    const char *nativeLibraryDir = GetNativeLibraryDir(env, activity->clazz);

    // libmonodroid.so carries the Android side of the runtime: its JNI_OnLoad
    // installs the bundled-assembly store that resolves the assemblies packed
    // into the APK. Loading it first is what lets mono find RhYciv.Android.
    char monodroidPath[600];
    snprintf(monodroidPath, sizeof(monodroidPath), "%s/libmonodroid.so", nativeLibraryDir);
    void *monodroid = dlopen(monodroidPath, RTLD_NOW);
    if (monodroid == NULL)
    {
        LOGE("dlopen libmonodroid.so: %s", dlerror());
    }

    PrepareDataDirectory(activity);

    char dataDir[512];
    snprintf(dataDir, sizeof(dataDir), "%s/rhyciv", activity->internalDataPath);
    ExtractAssemblies(activity, dataDir);

    // libmonodroid's JNI_OnLoad already ran mono_jit_init_version and created
    // the root domain on the main thread; reuse it rather than re-initialising
    // (a second mono_ee_interp_init would assert). Attach this thread to it.
    MonoDomain *domain = mono_get_root_domain();
    LOGI("root domain %p", domain);
    mono_jit_thread_attach(domain);
    mono_domain_set(domain, 1);

    char asmDir[600];
    snprintf(asmDir, sizeof(asmDir), "%s/assemblies", dataDir);
    setenv("MONO_PATH", asmDir, 1);
    LOGI("MONO_PATH=%s", asmDir);

    char entryPath[700];
    snprintf(entryPath, sizeof(entryPath), "%s/RhYciv.Android.dll", asmDir);
    int status = 0;
    MonoAssembly *assembly = mono_assembly_open(entryPath, &status);
    if (assembly == NULL)
    {
        LOGE("mono_assembly_open(%s) failed, status=%d", entryPath, status);
        return 1;
    }
    LOGI("loaded RhYciv.Android");

    MonoClass *entryClass = mono_class_from_name(mono_assembly_get_image(assembly), "RhYciv.Android", "Entry");
    MonoMethod *runMethod = mono_class_get_method_from_name(entryClass, "Run", 0);
    if (entryClass == NULL || runMethod == NULL)
    {
        LOGE("RhYciv.Android.Entry.Run not found");
        return 1;
    }

    LOGI("starting the game loop");
    setenv("MONO_LOG_LEVEL", "debug", 1);
    setenv("MONO_LOG_MASK", "gc,loader,thread,assembly", 1);
    MonoObject *exc = NULL;
    mono_runtime_invoke(runMethod, mono_object_new(domain, entryClass), NULL, &exc);
    if (exc != NULL)
    {
        MonoObject *s = mono_object_to_string(exc, NULL);
        LOGE("Entry.Run threw: %s", s ? mono_string_to_utf8(s) : "?");
        return 1;
    }
    LOGI("game loop returned");
    return 0;
}

// A trace hook the managed code calls to mark progress through startup; it
// lands in logcat under the rhyciv tag, which is how a hang before the first
// frame is localised to a step.
void RhyCivTrace(const char *msg)
{
    __android_log_print(ANDROID_LOG_INFO, LOG_TAG, "%s", msg);
}