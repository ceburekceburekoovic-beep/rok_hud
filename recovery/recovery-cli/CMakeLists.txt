cmake_minimum_required(VERSION 3.24)

project(rok_hud_recovery_cli LANGUAGES CXX)

add_executable(rok-hud-recovery-cli src/main.cpp)
target_compile_features(rok-hud-recovery-cli PRIVATE cxx_std_20)

if(MSVC)
    target_compile_options(rok-hud-recovery-cli PRIVATE /W4 /WX /permissive-)
else()
    target_compile_options(rok-hud-recovery-cli PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()
