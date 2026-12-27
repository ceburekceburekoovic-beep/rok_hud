cmake_minimum_required(VERSION 3.24)

cmake_policy(SET CMP0091 NEW)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

project(rok_hud_recovery_cli LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

add_executable(rok-hud-recovery-cli src/main.cpp)

if(MSVC)
    target_compile_options(rok-hud-recovery-cli PRIVATE /W4 /WX /permissive-)
else()
    target_compile_options(rok-hud-recovery-cli PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()
