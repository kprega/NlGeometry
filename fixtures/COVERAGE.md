# Fixture coverage matrix

26 fixtures. Every supported primitive, layout, and constraint appears in at
least one fixture; at least 3 fixtures combine a layout with a constraint;
the 6 assignment example prompts are shipped verbatim; 4 fixtures are
deliberately malformed, each covering a distinct rejection path.

| ID | Example prompt | Cells covered | Repair target |
|---|---|---|---|
| sphere_at_origin | Create a sphere of radius 5 at the origin. | P:sphere | — |
| grid_red_cubes_spacing | Make a 3x3 grid of red cubes with 2 units of spacing. | P:box, L:grid | — |
| cone_on_cylinder | Place a cone on top of a cylinder. | P:cylinder, P:cone, C:on_top_of | — |
| sphere_ring_on_box | Arrange 6 spheres in a circle of radius 10, centered on a large flat box. | L:radial, C:at_center_of, combo | — |
| simple_table | Build a simple table: a wide flat box on top of four vertical cylinders arranged as a grid. | combo | — |
| stacked_cubes_on_base | Stack five cubes of decreasing size on top of a wide base. | L:stacked, combo | — |
| plane_basic | Create a flat plane 10 by 6 units. | P:plane | — |
| linear_row_of_spheres | Line up 5 spheres in a row with 1 unit of spacing. | L:linear | — |
| box_beside_box | Put a blue box beside a gray box. | C:beside | — |
| sphere_inside_box | Place a small sphere inside a large box. | C:inside | — |
| cylinder_aligned_with_box | Align a marker box with a cylinder post on the z axis. | C:aligned_with | — |
| grid_cubes_on_box | Make a 3x3 grid of cubes on top of a box. | L:grid, C:on_top_of, combo | — |
| cone_solo_colored | Create a green cone with radius 2 and height 5. | P:cone variant | — |
| cylinder_solo_hex | Create a cylinder radius 1.5 height 6 colored #336699. | P:cylinder variant | — |
| radial_cones_no_orient | Arrange 8 cones in a circle of radius 6 without orientation. | L:radial variant | — |
| radial_oriented_signs | Arrange 4 boxes in a circle of radius 5, each rotated to face outward, starting at 45 degrees. | L:radial variant | — |
| grid_spheres_custom_spacing | Make a 2x4 grid of spheres with 3 units of horizontal spacing and 1 unit of vertical spacing. | L:grid variant | — |
| stacked_no_scale | Stack 4 identical boxes directly on each other. | L:stacked variant | — |
| linear_beside_combo | Line up 3 cylinders in a row beside a tall box. | L:linear, C:beside, combo | — |
| inside_layout_combo | Put a grid of small spheres inside a large box. | L:grid, C:inside, combo | — |
| aligned_layout_combo | Align a row of five cones with a reference cylinder on the x axis. | L:linear, C:aligned_with, combo | — |
| malformed_unterminated_string | Create a red sphere with radius 4. | malformed: structurally invalid (NLG102) | sphere_repair_ok |
| sphere_repair_ok | Make a red ball four units in radius. | repair target | — |
| unresolvable_ref_missing_base | Put a cube on top of the table base. | malformed: NLG205 | — |
| contradictory_constraints_sphere | Place a sphere on top of box a and also align it with box b on the z axis. | malformed: NLG303 | — |
| unsupported_operation_chair | Build a chair. | malformed: NLG207 | — |
