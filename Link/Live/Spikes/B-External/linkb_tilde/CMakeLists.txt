# linkb~ (candidate B of Link Phase 2, plan §5.3, D12): a universal external built on the Max SDK
# with CMake, placed beside the device that uses it.
cmake_minimum_required(VERSION 3.19)
set(C74_MAX_API_DIR ${CMAKE_CURRENT_SOURCE_DIR}/../third_party/max-sdk-base)
set(C74_LIBRARY_OUTPUT_DIRECTORY ${CMAKE_CURRENT_SOURCE_DIR}/..)
set(CMAKE_OSX_ARCHITECTURES "arm64;x86_64" CACHE STRING "")
include(${C74_MAX_API_DIR}/script/max-pretarget.cmake)
include_directories("${C74_INCLUDES}")
add_library(${PROJECT_NAME} MODULE linkb_tilde.c)
include(${C74_MAX_API_DIR}/script/max-posttarget.cmake)
