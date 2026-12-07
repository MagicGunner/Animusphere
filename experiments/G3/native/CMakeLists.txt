cmake_minimum_required(VERSION 3.20)
project(animusphere_g3_abi_v1 C)

set(CMAKE_C_STANDARD 11)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)

option(AS_G3_BUILD_FAULT_FIXTURE "Build test-only fault-injection fixture DLL" ON)

set(OPENBLAS_INSTALL_DIR "" CACHE PATH "Install prefix of self-built OpenBLAS v0.3.30 static library")
if(NOT OPENBLAS_INSTALL_DIR)
    message(FATAL_ERROR "OPENBLAS_INSTALL_DIR must be set to the self-built OpenBLAS v0.3.30 prefix.")
endif()

find_path(OPENBLAS_INCLUDE_DIR
    NAMES lapacke.h openblas_config.h
    PATHS "${OPENBLAS_INSTALL_DIR}/include/openblas" "${OPENBLAS_INSTALL_DIR}/include"
    NO_DEFAULT_PATH
    REQUIRED
)

find_library(OPENBLAS_STATIC_LIB
    NAMES openblas libopenblas.a openblas.lib
    PATHS "${OPENBLAS_INSTALL_DIR}/lib" "${OPENBLAS_INSTALL_DIR}/lib64"
    NO_DEFAULT_PATH
    REQUIRED
)

add_library(animusphere_g3_abi_v1 SHARED
    as_g3_abi_v1.c
    as_g3_abi_v1.h
)

target_include_directories(animusphere_g3_abi_v1 PRIVATE "${OPENBLAS_INCLUDE_DIR}")
target_link_libraries(animusphere_g3_abi_v1 PRIVATE "${OPENBLAS_STATIC_LIB}")

if(MSVC)
    target_compile_options(animusphere_g3_abi_v1 PRIVATE /W4 /WX /fp:precise /GL-)
    target_sources(animusphere_g3_abi_v1 PRIVATE as_g3_abi_v1.def)
    target_link_options(animusphere_g3_abi_v1 PRIVATE
        /MAP:$<TARGET_FILE_DIR:animusphere_g3_abi_v1>/animusphere_g3_abi_v1.map
        /OPT:REF
        /OPT:ICF
        /DYNAMICBASE
        /NXCOMPAT
        /HIGHENTROPYVA
    )
elseif(APPLE)
    target_compile_options(animusphere_g3_abi_v1 PRIVATE -Wall -Wextra -Werror -fno-fast-math -fvisibility=hidden)
    target_link_options(animusphere_g3_abi_v1 PRIVATE
        -Wl,-exported_symbols_list,${CMAKE_CURRENT_SOURCE_DIR}/as_g3_abi_v1.exp
        -Wl,-map,$<TARGET_FILE_DIR:animusphere_g3_abi_v1>/animusphere_g3_abi_v1.map
    )
    set_target_properties(animusphere_g3_abi_v1 PROPERTIES
        INSTALL_NAME_DIR "@loader_path"
        BUILD_WITH_INSTALL_RPATH ON
        INSTALL_RPATH "@loader_path"
    )
    target_link_libraries(animusphere_g3_abi_v1 PRIVATE m)
else()
    target_compile_options(animusphere_g3_abi_v1 PRIVATE -Wall -Wextra -Werror -fno-fast-math -fvisibility=hidden)
    target_link_options(animusphere_g3_abi_v1 PRIVATE
        -Wl,--version-script=${CMAKE_CURRENT_SOURCE_DIR}/as_g3_abi_v1.ld
        -Wl,-Map=$<TARGET_FILE_DIR:animusphere_g3_abi_v1>/animusphere_g3_abi_v1.map
        -Wl,-z,relro,-z,now
        -Wl,-z,noexecstack
    )
    set_target_properties(animusphere_g3_abi_v1 PROPERTIES
        BUILD_WITH_INSTALL_RPATH ON
        INSTALL_RPATH "$ORIGIN"
    )
    target_link_libraries(animusphere_g3_abi_v1 PRIVATE m)
endif()

if(AS_G3_BUILD_FAULT_FIXTURE)
    add_library(animusphere_g3_abi_fault_fixture SHARED
        as_g3_abi_fault_fixture.c
        as_g3_abi_v1.h
    )
    if(MSVC)
        target_compile_options(animusphere_g3_abi_fault_fixture PRIVATE /W4 /WX /fp:precise)
        target_sources(animusphere_g3_abi_fault_fixture PRIVATE as_g3_abi_fault_fixture.def)
    elseif(APPLE)
        target_compile_options(animusphere_g3_abi_fault_fixture PRIVATE -Wall -Wextra -Werror -fno-fast-math -fvisibility=hidden)
        target_link_options(animusphere_g3_abi_fault_fixture PRIVATE
            -Wl,-exported_symbols_list,${CMAKE_CURRENT_SOURCE_DIR}/as_g3_abi_v1.exp
        )
        target_link_libraries(animusphere_g3_abi_fault_fixture PRIVATE m)
    else()
        target_compile_options(animusphere_g3_abi_fault_fixture PRIVATE -Wall -Wextra -Werror -fno-fast-math -fvisibility=hidden)
        target_link_options(animusphere_g3_abi_fault_fixture PRIVATE
            -Wl,--version-script=${CMAKE_CURRENT_SOURCE_DIR}/as_g3_abi_v1.ld
        )
        target_link_libraries(animusphere_g3_abi_fault_fixture PRIVATE m)
    endif()
endif()
