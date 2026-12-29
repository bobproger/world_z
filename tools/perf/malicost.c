/* malicost <шейдер.spv> <v|f> <gpu 9091=G57> <mediump 0|1> — такты Mali по открытому компилятору Panfrost */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "compiler/nir/nir.h"
#include "compiler/nir/nir_builder.h"
#include "compiler/spirv/nir_spirv.h"
#include "compiler/glsl_types.h"
#include "util/u_dynarray.h"
#include "bifrost_compile.h"

static bool lower(nir_builder *b, nir_instr *instr, void *data)
{
   if (instr->type == nir_instr_type_tex) {
      nir_tex_instr *t = nir_instr_as_tex(instr);
      b->cursor = nir_before_instr(instr);
      bool did = false;
      for (int k = 0; k < 2; k++) {
         int i = nir_tex_instr_src_index(t, k ? nir_tex_src_sampler_deref : nir_tex_src_texture_deref);
         if (i < 0) continue;
         nir_variable *v = nir_deref_instr_get_variable(nir_src_as_deref(t->src[i].src));
         if (k) t->sampler_index = v->data.binding & 15; else t->texture_index = v->data.binding & 63;
         nir_tex_instr_remove_src(t, i);
         did = true;
      }
      return did;
   }
   if (instr->type != nir_instr_type_intrinsic) return false;
   nir_intrinsic_instr *in = nir_instr_as_intrinsic(instr);
   if (in->intrinsic == nir_intrinsic_vulkan_resource_index) {
      b->cursor = nir_before_instr(instr);
      nir_def_rewrite_uses(&in->def, nir_imm_ivec2(b, 0, 0));
      nir_instr_remove(instr); return true;
   }
   if (in->intrinsic == nir_intrinsic_load_vulkan_descriptor) {
      b->cursor = nir_before_instr(instr);
      nir_def_rewrite_uses(&in->def, in->src[0].ssa);
      nir_instr_remove(instr); return true;
   }
   return false;
}

/* Размер окна и номер первого экземпляра телефон держит в быстрых регистрах: для подсчёта тактов хватает чисел. */
static bool sysvals(nir_builder *b, nir_instr *instr, void *data)
{
   if (instr->type != nir_instr_type_intrinsic) return false;
   nir_intrinsic_instr *in = nir_instr_as_intrinsic(instr); nir_def *v;
   b->cursor = nir_before_instr(instr);
   if (in->intrinsic == nir_intrinsic_load_viewport_scale) v = nir_imm_vec3(b, 1230.0f, 540.0f, 0.5f);
   else if (in->intrinsic == nir_intrinsic_load_viewport_offset) v = nir_imm_vec3(b, 1230.0f, 540.0f, 0.5f);
   else if (in->intrinsic == nir_intrinsic_load_base_instance || in->intrinsic == nir_intrinsic_load_draw_id) v = nir_imm_int(b, 0);
   else return false;
   nir_def_rewrite_uses(&in->def, v); nir_instr_remove(instr); return true;
}

int main(int argc, char **argv)
{
   FILE *f = fopen(argv[1], "rb"); fseek(f, 0, SEEK_END); long n = ftell(f); rewind(f);
   uint32_t *w = malloc(n); if (fread(w, 1, n, f) != n) return 1; fclose(f);
   gl_shader_stage stage = argv[2][0] == 'v' ? MESA_SHADER_VERTEX : MESA_SHADER_FRAGMENT;
   unsigned gpu = strtoul(argc > 3 ? argv[3] : "9091", 0, 16); bool med = argc > 4 && atoi(argv[4]);
   glsl_type_singleton_init_or_ref();
   struct spirv_to_nir_options so = { .environment = NIR_SPIRV_VULKAN, .ubo_addr_format = nir_address_format_32bit_index_offset, .ssbo_addr_format = nir_address_format_64bit_global_32bit_offset, .mediump_16bit_alu = med, .mediump_16bit_derivatives = med };
   nir_shader *nir = spirv_to_nir(w, n / 4, NULL, 0, stage, "main", &so, &bifrost_nir_options_v9);
   if (!nir) { printf("не разобрал\n"); return 1; }
   NIR_PASS_V(nir, nir_lower_variable_initializers, nir_var_function_temp);
   NIR_PASS_V(nir, nir_lower_returns); NIR_PASS_V(nir, nir_inline_functions); NIR_PASS_V(nir, nir_copy_prop); NIR_PASS_V(nir, nir_opt_deref);
   nir_remove_non_entrypoints(nir);
   NIR_PASS_V(nir, nir_lower_variable_initializers, ~nir_var_function_temp);
   NIR_PASS_V(nir, nir_split_var_copies); NIR_PASS_V(nir, nir_lower_var_copies);
   NIR_PASS_V(nir, nir_lower_io_to_temporaries, nir_shader_get_entrypoint(nir), true, true);
   NIR_PASS_V(nir, nir_lower_indirect_derefs, nir_var_shader_in | nir_var_shader_out, UINT32_MAX);
   NIR_PASS_V(nir, nir_opt_copy_prop_vars); NIR_PASS_V(nir, nir_opt_combine_stores, nir_var_all); NIR_PASS_V(nir, nir_opt_loop);
   NIR_PASS_V(nir, nir_shader_instructions_pass, lower, nir_metadata_block_index | nir_metadata_dominance, NULL);
   NIR_PASS_V(nir, nir_lower_explicit_io, nir_var_mem_ubo, nir_address_format_32bit_index_offset);
   NIR_PASS_V(nir, nir_lower_system_values);
   NIR_PASS_V(nir, nir_split_var_copies); NIR_PASS_V(nir, nir_lower_var_copies);
   nir_assign_io_var_locations(nir, nir_var_shader_in, &nir->num_inputs, stage);
   nir_assign_io_var_locations(nir, nir_var_shader_out, &nir->num_outputs, stage);
   NIR_PASS_V(nir, nir_lower_global_vars_to_local);
   nir_shader_gather_info(nir, nir_shader_get_entrypoint(nir));
   if (nir->info.num_ubos < 1) nir->info.num_ubos = 1;
   bifrost_preprocess_nir(nir, gpu);
   NIR_PASS_V(nir, nir_shader_instructions_pass, sysvals, nir_metadata_block_index | nir_metadata_dominance, NULL);
   struct panfrost_compile_inputs in = { .gpu_id = gpu, .no_ubo_to_push = false, .no_idvs = false };
   struct util_dynarray bin; util_dynarray_init(&bin, NULL);
   struct pan_shader_info info; memset(&info, 0, sizeof info);
   setenv("BIFROST_MESA_DEBUG", "shaderdb,internal,novalidate", 1);
   bifrost_compile_shader_nir(nir, &in, &bin, &info);
   return 0;
}
