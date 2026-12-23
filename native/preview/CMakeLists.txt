cmake_minimum_required(VERSION 3.25)
project(NZipPreviewHandler LANGUAGES CXX)

if(NOT WIN32 OR NOT MSVC)
  message(FATAL_ERROR "NZip Preview Handler must be built with MSVC on Windows.")
endif()

add_library(NZipPreview SHARED NZipPreviewHandler.cpp NZipPreview.def)
target_compile_features(NZipPreview PRIVATE cxx_std_17)
target_compile_definitions(NZipPreview PRIVATE
  WIN32_LEAN_AND_MEAN
  NOMINMAX
  UNICODE
  _UNICODE
  _WIN32_WINNT=0x0A00
)
target_link_libraries(NZipPreview PRIVATE ole32 shell32 shlwapi uuid)
set_target_properties(NZipPreview PROPERTIES
  OUTPUT_NAME "NZipPreview"
  PREFIX ""
)

# Let multi-config generators (Visual Studio) place the DLL in their normal
# configuration directory, e.g. <build>/Release/NZipPreview.dll. Avoid
# escaping CMake variables here: that previously created a literal nested path.

# Ship the COM DLL without requiring a separate MSVC runtime installation.
set_property(TARGET NZipPreview PROPERTY
  MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>"
)
