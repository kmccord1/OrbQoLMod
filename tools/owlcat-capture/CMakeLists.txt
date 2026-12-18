cmake_minimum_required(VERSION 3.14)
project(owl_capture CXX)

add_executable(owl_capture owl_capture.cpp)
set_property(TARGET owl_capture PROPERTY CXX_STANDARD 17)
target_link_libraries(owl_capture PRIVATE owlcat_mono_profiler_client)
