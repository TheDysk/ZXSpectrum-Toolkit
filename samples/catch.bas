' Catch the falling stars. O = left, P = right. Runs on every model.
#INT score,lives,x,sx,sy,k
#UDG a
...##...
...##...
########
.######.
..####..
.######.
.##..##.
#......#
........
########
########
.######.
..####..
..####..
........
........
#END
@start
BORDER 0: PAPER 0: INK 7: BRIGHT 1: CLS
LET score=0: LET lives=3: LET x=15
PRINT AT 0,0; INK 6;"Score 0"; AT 0,24;"Lives 3"
@newstar
LET sx=INT (RND*30)+1: LET sy=1
@fall
PRINT AT sy,sx; INK 6;"\a"; AT 21,x; INK 5;" \b\b "
PAUSE 3
PRINT AT sy,sx;" "
LET k=CODE INKEY$
IF (k=111 OR k=79) AND x>0 THEN LET x=x-1
IF (k=112 OR k=80) AND x<28 THEN LET x=x+1
LET sy=sy+1
IF sy<21 THEN GO TO @fall
IF sx>=x AND sx<=x+3 THEN LET score=score+10: BEEP .02,24: PRINT AT 0,6; INK 6;score: GO TO @newstar
LET lives=lives-1: BEEP .2,-12: PRINT AT 0,30; INK 6;lives
IF lives>0 THEN GO TO @newstar
PRINT AT 10,11; FLASH 1;"GAME OVER"; FLASH 0; AT 12,6;"Press a key to play"
PAUSE 25
PAUSE 0
GO TO @start
